using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Threading;
using Microsoft.Win32;
using REViceEditor.Controls;
using REViceEditor.Export;

namespace REViceEditor;

public partial class MainWindow
{
    private const string CannotOpenClip = "Couldn’t open this video. Check the file and codec.";
    private const string MissingCodecMessage = "Couldn’t play this video. Windows is missing a decoder.";
    private const string CompatibilityFailed = "Couldn’t prepare a playable preview. Check the file and codec.";
    private const string PreparingSpeedPreview = "Preparing speed preview…";
    private const string PreviewAudioTrackLabel = "Preview audio track ";
    private const int WindowsCodecNotFound = unchecked((int)0xC00D109B);
    private const int MediaFoundationCodecNotFound = unchecked((int)0xC00D5212);
    private static readonly string[] SupportedVideoExtensions = [".mp4", ".mkv", ".mov"];

    private readonly DispatcherTimer _playbackTimer = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private PreviewPlayback? _pendingClip;
    private PreviewPlayback? _activeClip;
    private PreviewPlayback? _loadingClip;
    private TimelineClip? _candidate;
    private TimelineClip? _playbackItem;
    private bool _appendCandidate;
    private double _requestedPosition;
    private CancellationTokenSource? _compatiblePreviewJob;
    private CancellationTokenSource? _audioChannelPreviewJob;
    private CancellationTokenSource? _speedPreviewJob;
    private (double Rate, int Channels) _speedPreviewRequest;
    private readonly LinkedList<TimelineClip> _speedPreviewCache = new();
    private readonly HashSet<TimelineClip> _previewOwners = [];
    private bool _isPlaying;
    private bool _resumeAfterScrub;
    private bool _updatingPlayheadFromPlayback;
    private DispatcherTimer? _previewStatusTimer;
    private enum PreviewPreparation { SelectAudio, Compatibility, ConvertVideo }

    private static readonly DependencyPropertyKey IsInitialVideoLoadingPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(IsInitialVideoLoading), typeof(bool), typeof(MainWindow),
            new PropertyMetadata(false));

    public static readonly DependencyProperty IsInitialVideoLoadingProperty = IsInitialVideoLoadingPropertyKey.DependencyProperty;

    public bool IsInitialVideoLoading => (bool)GetValue(IsInitialVideoLoadingProperty);

    private static readonly DependencyPropertyKey IsPlaybackLoadingPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(IsPlaybackLoading), typeof(bool), typeof(MainWindow),
            new PropertyMetadata(false));

    public static readonly DependencyProperty IsPlaybackLoadingProperty = IsPlaybackLoadingPropertyKey.DependencyProperty;

    public bool IsPlaybackLoading => (bool)GetValue(IsPlaybackLoadingProperty);

    private static readonly DependencyPropertyKey IsVideoLoadingPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(IsVideoLoading), typeof(bool), typeof(MainWindow),
            new PropertyMetadata(false));

    public static readonly DependencyProperty IsVideoLoadingProperty = IsVideoLoadingPropertyKey.DependencyProperty;

    public bool IsVideoLoading => (bool)GetValue(IsVideoLoadingProperty);
    private bool _appendLoading;

    private void UpdatePlaybackLoadingState()
    {
        bool waiting = !IsInitialVideoLoading && (_loadingClip != null || _speedPreviewJob != null || _appendLoading);
        SetValue(IsPlaybackLoadingPropertyKey, waiting);
    }

    private void UpdateVideoLoadingLock()
    {
        bool loading = _candidate != null || _compatiblePreviewJob != null || _photoOpenJob != null;
        bool appending = loading && _appendCandidate;
        _appendLoading = appending;
        SetValue(IsVideoLoadingPropertyKey, loading);

        bool hasClips = _clips.Count > 0;
        if (OpenVideoButton != null)
            OpenVideoButton.IsEnabled = !loading;
        if (AddVideoButton != null)
            AddVideoButton.IsEnabled = !loading && hasClips;
        if (EmptyStateLayer != null)
        {
            EmptyStateLayer.IsEnabled = !loading;
            EmptyStateLayer.Cursor = loading ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand;
        }
        if (PlayPauseButton != null)
            PlayPauseButton.IsEnabled = hasClips && !_adjustDragActive && !appending;

        UpdatePlaybackLoadingState();
    }

    private void OnOpenVideoClick(object sender, RoutedEventArgs e)
    {
        if (IsVideoLoading) return;
        if (_clips.Count > 0 || IsImageMode)
        {
            OpenOpenConfirmPopup();
            return;
        }
        ChooseVideo(false);
    }
    private void OnAddVideoClick(object sender, RoutedEventArgs e)
    {
        if (IsVideoLoading) return;
        OpenAddVideoModal();
    }

    private void ChooseVideo(bool append)
    {
        if (IsVideoLoading) return;
        if (append && _clips.Count == 0) return;
        if (!append && OpenFileCommand?.CanExecute(null) == true)
        {
            OpenFileCommand.Execute(null);
            return;
        }
        if (!append && OpenFileRequested != null)
        {
            OpenFileRequested.Invoke(this, EventArgs.Empty);
            return;
        }
        string patterns = string.Join(';', SupportedVideoExtensions.Select(extension => $"*{extension}"));
        var picker = new OpenFileDialog
        {
            Title = append ? "Add video" : "Open file",
            Filter = append ? $"Video files ({patterns})|{patterns}" :
                $"Photos and videos|{PhotoDocument.OpenPatterns};{patterns}|Images|{PhotoDocument.OpenPatterns}|Video files|{patterns}|All files (*.*)|*.*",
            FilterIndex = 1,
            CheckFileExists = true,
            Multiselect = false
        };

        if (picker.ShowDialog(this) == true)
        {
            if (append) CloseAddVideoModal(animate: false);
            RequestOpen(picker.FileName, append);
        }
    }

    private void OpenPreviewClip(string path) => RequestOpen(path, false);

    internal void OpenStartupVideo(string path)
    {
        try
        {
            OpenPreviewClip(Path.GetFullPath(path));
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException)
        {
            SetPreviewStatus("Couldn’t open the file. Check the path.");
        }
    }

    private void RequestOpen(string path, bool append)
    {
        if (IsVideoLoading) return;
        if (!Uri.TryCreate(path, UriKind.Absolute, out var originalSource) || !originalSource.IsFile || originalSource.IsUnc)
        {
            SetPreviewStatus("Choose a local image or video file.");
            return;
        }
        if (!File.Exists(originalSource.LocalPath))
        {
            SetPreviewStatus("Couldn’t open the file. It is missing or inaccessible.");
            return;
        }

        if (!SupportedVideoExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
        {
            if (append) SetPreviewStatus("Only video files can be added to the timeline.");
            else _ = OpenPhotoAsync(originalSource.LocalPath);
            return;
        }

        bool isAppend = append && _clips.Count > 0;
        if (isAppend && _isPlaying)
            SetPreviewPlaying(false, capturePosition: true);

        CancelCandidate(replacing: true);
        var item = new TimelineClip(originalSource);
        _candidate = item;
        _appendCandidate = isAppend;
        SetValue(IsInitialVideoLoadingPropertyKey, _clips.Count == 0 && !IsImageMode);
        UpdateVideoLoadingLock();
        if (_clips.Count == 0)
            Dispatcher.BeginInvoke(AlignTimelineLoadingDots, DispatcherPriority.Loaded);
        if (CompatiblePreview.IsAvailable && ExportTools.FfprobeAvailable &&
            Path.GetExtension(path).ToLowerInvariant() is ".mp4" or ".mov")
        {
            StartCompatiblePreview(item, PreviewPreparation.SelectAudio);
        }
        else
        {
            StagePreviewClip(item);
        }
    }

    private void StagePreviewClip(TimelineClip item)
    {
        var clip = CreatePlayer(item);
        _pendingClip = clip;
        SetPreviewStatus("Opening video…");
        clip.Open();
    }

    private PreviewPlayback CreatePlayer(TimelineClip item, CompatiblePreview? speedCopy = null)
    {
        var copy = speedCopy ?? GetPreviewCopyForChannelMode(item);
        var clip = new PreviewPlayback(item.OriginalSource, copy) { Speed = item.Speed };
        ApplyAudioSettingsToPlayer(clip);
        clip.Opened += OnPreviewClipOpened;
        clip.Failed += OnPreviewClipFailed;
        clip.Ended += OnPreviewClipEnded;
        PreviewMediaHost.Children.Add(clip.View);
        return clip;
    }

    private CompatiblePreview? GetPreviewCopyForChannelMode(TimelineClip item) => AudioChannelMode switch
    {
        "Mono" => item.MonoPreview ?? item.Compatibility,
        "Stereo" => item.StereoPreview ?? item.Compatibility,
        _ => item.Compatibility
    };

    private void ApplyAudioSettingsToPlayer(PreviewPlayback? clip)
    {
        if (clip == null) return;
        clip.Volume = Math.Clamp(AudioVolume / 100.0, 0.0, 1.0);
        clip.IsMuted = IsAudioMuted;
    }

    private void UpdatePreviewAudioVolume()
    {
        ApplyAudioSettingsToPlayer(_activeClip);
        ApplyAudioSettingsToPlayer(_loadingClip);
    }

    private void CancelAudioChannelPreview()
    {
        var job = _audioChannelPreviewJob;
        _audioChannelPreviewJob = null;
        job?.Cancel();
    }

    private void ApplyPreviewAudioChannelMode()
    {
        CancelAudioChannelPreview();
        if (_playbackItem is not { } item) return;
        if (NeedsSpeedPreview(item))
        {
            SeekPreview(_editedPlayhead);
            return;
        }

        string mode = AudioChannelMode;
        if (mode == "Same as source")
        {
            SwitchPlayerToCopy(item, item.Compatibility);
            return;
        }

        if (mode == "Stereo")
        {
            if (item.StereoPreview is { } stereo)
            {
                SwitchPlayerToCopy(item, stereo);
                return;
            }
            if (item.Compatibility is { } compat && (item.PreviewAudioTrack?.Channels ?? 2) == 2)
            {
                SwitchPlayerToCopy(item, compat);
                return;
            }
            StartChannelPreviewPreparation(item, channels: 2);
            return;
        }

        if (mode == "Mono")
        {
            if (item.MonoPreview is { } mono)
            {
                SwitchPlayerToCopy(item, mono);
                return;
            }
            StartChannelPreviewPreparation(item, channels: 1);
        }
    }

    private void SwitchPlayerToCopy(TimelineClip item, CompatiblePreview? copy)
    {
        if (NeedsSpeedPreview(item)) return;
        if (_activeClip != null && ReferenceEquals(_activeClip.ActivePreviewCopy, copy)) return;
        if (_loadingClip != null && ReferenceEquals(_loadingClip.ActivePreviewCopy, copy)) return;

        bool wasPlaying = _isPlaying;
        double position = _activeClip != null
            ? _activeClip.Position.TotalSeconds
            : item.SourceTime(_editedPlayhead);
        _requestedPosition = Math.Clamp(position, item.TrimStart, item.TrimEnd);

        ReleaseCurrentPlayer();
        _playbackItem = item;
        var player = new PreviewPlayback(item.OriginalSource, copy) { Speed = item.Speed };
        ApplyAudioSettingsToPlayer(player);
        player.Opened += OnPreviewClipOpened;
        player.Failed += OnPreviewClipFailed;
        player.Ended += OnPreviewClipEnded;
        PreviewMediaHost.Children.Add(player.View);
        _loadingClip = player;
        _isPlaying = wasPlaying;
        UpdatePlaybackLoadingState();
        player.Open();
        RefreshFilterTiles();
    }

    private async void StartChannelPreviewPreparation(TimelineClip item, int channels)
    {
        if (!CompatiblePreview.IsAvailable)
        {
            SetPreviewStatus("FFmpeg helper is required to preview converted audio channels.");
            return;
        }

        var job = new CancellationTokenSource();
        _audioChannelPreviewJob = job;
        var videoCopy = item.Compatibility is { VideoConverted: true } converted ? converted : null;
        string path = videoCopy?.PlaybackUri.LocalPath ?? item.OriginalSource.LocalPath;
        bool isMkv = string.Equals(Path.GetExtension(path), ".mkv", StringComparison.OrdinalIgnoreCase);
        CompatiblePreview? prepared = null;
        try
        {
            prepared = await Task.Run(() => CompatiblePreview.PrepareAsync(path,
                job.Token, channels, isMkv, videoCopy == null ? item.PreviewAudioTrack : null), job.Token);
            if (_audioChannelPreviewJob != job || !_clips.Contains(item))
            {
                prepared.Dispose();
                prepared = null;
                return;
            }

            if (channels == 1) item.MonoPreview = prepared;
            else item.StereoPreview = prepared;
            _previewOwners.Add(item);
            var installed = prepared;
            prepared = null;

            string expectedMode = channels == 1 ? "Mono" : "Stereo";
            if (_playbackItem == item && AudioChannelMode == expectedMode)
                SwitchPlayerToCopy(item, installed);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception)
        {
            if (_audioChannelPreviewJob == job)
                SetPreviewStatus($"Couldn’t prepare {(channels == 1 ? "mono" : "stereo")} preview audio.");
            Trace.TraceWarning("Channel preview failed: {0}", error.Message);
        }
        finally
        {
            prepared?.Dispose();
            if (_audioChannelPreviewJob == job) _audioChannelPreviewJob = null;
            job.Dispose();
        }
    }

    private void OnPreviewClipOpened(PreviewPlayback clip)
    {
        if (clip == _loadingClip)
        {
            _loadingClip = null;
            _activeClip = clip;
            UpdatePlaybackLoadingState();
            if (_playbackItem is { } playingItem) clip.Speed = playingItem.Speed;
            clip.View.Visibility = Visibility.Visible;
            if (_isPlaying) clip.Play();
            clip.Position = TimeSpan.FromSeconds(_requestedPosition);
            if (PreviewStatusText.Text == PreparingSpeedPreview) SetPreviewStatus("");
            RefreshAdjustedPreview();
            return;
        }
        if (clip != _pendingClip || _candidate is not { } item) return;
        _candidate = null;
        item.Duration = clip.Duration.TotalSeconds;
        item.TrimEnd = item.Duration;
        item.VideoWidth = clip.VideoWidth;
        item.VideoHeight = clip.VideoHeight;
        if (item.Compatibility is { VideoConverted: true } &&
            item.PreviewSourceInfo?.Tracks.FirstOrDefault(track => track.Kind == "video") is { } originalVideo)
        {
            double sar = ExportTools.Rate(originalVideo.SampleAspectRatio.Replace(':', '/'));
            int width = (int)Math.Round(originalVideo.Width * (sar > 0 ? sar : 1));
            (item.VideoWidth, item.VideoHeight) = Math.Abs(originalVideo.Rotation % 180) == 90
                ? (originalVideo.Height, width) : (width, originalVideo.Height);
        }

        if (_appendCandidate)
        {
            _appendCandidate = false;
            ReleaseClip(ref _pendingClip);
            var before = CaptureSnapshot();
            // Add item to _clips BEFORE PushUndoSnapshot so DisposeUnreferencedClips keeps its preview proxy alive!
            _clips.Add(item);
            PushUndoSnapshot(before);
            RebuildTimeline();
            UpdateVideoLoadingLock();
            UpdateHistoryPill(_clips.Count > 0, animate: _isLoaded);
            SetPreviewStatus("");
            return;
        }

        SetPreviewPlaying(false);
        CancelStripScrub();
        _resumeAfterScrub = false;
        _playheadThumb?.CancelDrag();
        ReleaseCurrentPlayer();
        if (IsImageMode) ClearPhotoDocument();
        _clips.Clear();
        // Add item to _clips BEFORE ResetHistory so DisposeUnreferencedClips keeps its preview proxy alive while disposing old clips!
        _clips.Add(item);
        ResetHistory();
        ResetProjectAdjustments();
        ResetProjectFilters();
        _userEditedSaveFileName = false;
        _selectedClip = item;
        _editedPlayhead = 0;
        RebuildTimeline();
        _pendingClip = null;
        _activeClip = clip;
        _playbackItem = item;

        clip.View.Visibility = Visibility.Visible;
        ResetPreviewZoom();
        ApplyStaticPreviewState(isEmpty: false);
        UpdatePreviewBoxSize();
        SetValue(IsInitialVideoLoadingPropertyKey, false);
        _appendCandidate = false;
        UpdateVideoLoadingLock();
        SeekPreview(0);
        SetTimelineZoom(MinZoom);
        if (item.PreviewAudioTrack is { Count: > 1 } track)
            SetPreviewStatus($"{PreviewAudioTrackLabel}{track.Number} of {track.Count}", transient: true);
        else
            SetPreviewStatus("");
    }

    private void OnPreviewClipFailed(PreviewPlayback clip)
    {
        if (clip == _pendingClip && _candidate is { } item)
        {
            bool missingCodec = clip.DecoderError?.HResult is WindowsCodecNotFound or MediaFoundationCodecNotFound;
            var copy = clip.ActivePreviewCopy;
            if (clip.DecoderError is { } error)
                Trace.TraceWarning("Windows preview failed (0x{0:X8}): {1}", error.HResult, error.Message);
            ReleaseClip(ref _pendingClip);

            if (copy != null)
            {
                item.Compatibility?.Dispose();
                item.Compatibility = null;
                item.PreviewAudioTrack = null;
            }

            if (copy != null && item.PreviewPreparationWasAudioSelection)
            {
                item.PreviewPreparationWasAudioSelection = false;
                StagePreviewClip(item);
                return;
            }
            if (CompatiblePreview.IsAvailable && copy is not { VideoConverted: true } &&
                (missingCodec || ExportTools.FfprobeAvailable))
            {
                StartCompatiblePreview(item, copy == null ? PreviewPreparation.Compatibility : PreviewPreparation.ConvertVideo);
                return;
            }
            SetPreviewStatus(copy != null ? CompatibilityFailed : missingCodec ? MissingCodecMessage : CannotOpenClip);
            CancelCandidate();
        }
        else if (clip == _activeClip || clip == _loadingClip)
        {
            SetPreviewPlaying(false);
            _resumeAfterScrub = false;
            ReleaseCurrentPlayer();
            SetFilterThumbnailsLoading(false);
            SetPreviewStatus("Playback stopped because Windows couldn’t read the video.");
        }
    }

    private void StartCompatiblePreview(TimelineClip item, PreviewPreparation preparation)
    {
        var job = new CancellationTokenSource();
        _compatiblePreviewJob = job;
        SetPreviewStatus(preparation == PreviewPreparation.SelectAudio ? "Checking preview audio…" : "Checking preview compatibility…");
        _ = PrepareCompatiblePreviewAsync(item, job, preparation);
    }

    private async Task PrepareCompatiblePreviewAsync(TimelineClip item, CancellationTokenSource job, PreviewPreparation preparation)
    {
        CompatiblePreview? preview = null;
        CompatiblePreview.AudioTrack? audioTrack = null;
        SourceInfo? source = item.PreviewSourceInfo;
        bool selectAudio = preparation == PreviewPreparation.SelectAudio;
        bool noUsableVideo = false;
        CancellationToken token = job.Token;
        try
        {
            string path = item.OriginalSource.LocalPath;
            try
            {
                if (source == null && ExportTools.FfprobeAvailable)
                {
                    var watch = Stopwatch.StartNew();
                    source = await Task.Run(() => ExportTools.ProbeAsync(path, token), token).ConfigureAwait(false);
                    Trace.WriteLine($"Preview probe {Path.GetFileName(path)} {watch.ElapsedMilliseconds} ms");
                }
                if (source != null)
                {
                    var selection = Stopwatch.StartNew();
                    audioTrack = CompatiblePreview.FindPreferredAudioTrack(source);
                    Trace.WriteLine($"Preview audio selection {Path.GetFileName(path)} {selection.Elapsed.TotalMilliseconds:F2} ms");
                }
                var video = source?.Tracks.FirstOrDefault(track => track.Kind == "video");
                var audio = source?.Tracks.FirstOrDefault(track => track.Index == audioTrack?.Index);
                bool encodeVideo = preparation == PreviewPreparation.ConvertVideo ||
                    (!selectAudio && video != null && (video.Codec != "h264" ||
                        video.PixelFormat is not ("yuv420p" or "yuvj420p" or "")));

                if (!selectAudio || audioTrack is { Count: > 1 } && audio?.Codec == "aac")
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (_compatiblePreviewJob == job)
                            SetPreviewStatus(encodeVideo ? "Preparing compatible video…" : "Preparing compatible audio…");
                    });
                    var watch = Stopwatch.StartNew();
                    preview = await Task.Run(() => CompatiblePreview.PrepareAsync(path, token,
                        audioChannels: selectAudio || audio is { Codec: "aac", Channels: 2 } ? null : 2,
                        matroskaOnly: !selectAudio && Path.GetExtension(path).Equals(".mkv", StringComparison.OrdinalIgnoreCase),
                        audioTrack: audioTrack, encodeVideo: encodeVideo), token)
                        .ConfigureAwait(false);
                    Trace.WriteLine($"Preview copy {Path.GetFileName(path)} {watch.ElapsedMilliseconds} ms");
                }
            }
            catch (InvalidDataException error) when (source == null)
            {
                noUsableVideo = true;
                Trace.TraceWarning("Could not inspect preview media: {0}", error.Message);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception
                                          or System.Text.Json.JsonException)
            {
                Trace.TraceWarning("Could not prepare compatible preview: {0}", error.Message);
            }

            await Dispatcher.InvokeAsync(() =>
            {
                if (_compatiblePreviewJob != job) return;
                _compatiblePreviewJob = null;
                if (noUsableVideo)
                {
                    SetPreviewStatus("This file has no usable video track or duration.");
                    CancelCandidate();
                    return;
                }
                if (preview == null && !selectAudio)
                {
                    SetPreviewStatus(CompatibilityFailed);
                    CancelCandidate();
                    return;
                }

                item.Compatibility = preview;
                if (preview != null) _previewOwners.Add(item);
                item.PreviewAudioTrack = preview != null ? audioTrack : null;
                item.PreviewSourceInfo = source;
                item.PreviewPreparationWasAudioSelection = preview != null && selectAudio;
                preview = null;
                StagePreviewClip(item);
            }, DispatcherPriority.Normal).Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || Dispatcher.HasShutdownStarted)
        {
        }
        finally
        {
            preview?.Dispose();
            job.Dispose();
        }
    }

    private void CancelCompatiblePreview()
    {
        var job = _compatiblePreviewJob;
        _compatiblePreviewJob = null;
        job?.Cancel();
    }

    private void CancelCandidate(bool replacing = false)
    {
        var photoJob = _photoOpenJob;
        _photoOpenJob = null;
        photoJob?.Cancel();
        CancelCompatiblePreview();
        ReleaseClip(ref _pendingClip);
        if (_candidate is { } item) DisposeTimelineClip(item);
        _candidate = null;
        if (!replacing)
        {
            _appendCandidate = false;
            SetValue(IsInitialVideoLoadingPropertyKey, false);
        }
        UpdateVideoLoadingLock();
    }

    private void ReleaseCurrentPlayer()
    {
        var speedJob = _speedPreviewJob;
        _speedPreviewJob = null;
        speedJob?.Cancel();
        ClearAdjustedPreview();
        ReleaseClip(ref _loadingClip);
        ReleaseClip(ref _activeClip);
        _playbackItem = null;
        MenuSaveFrameButton.IsEnabled = false;
        UpdatePlaybackLoadingState();
    }

    private void ReleaseClip(ref PreviewPlayback? slot)
    {
        if (slot is not { } clip) return;
        slot = null;
        clip.Opened -= OnPreviewClipOpened;
        clip.Failed -= OnPreviewClipFailed;
        clip.Ended -= OnPreviewClipEnded;
        clip.Dispose();
        PreviewMediaHost.Children.Remove(clip.View);
    }

    private void ClosePreviewPlayback()
    {
        _previewStatusTimer?.Stop();
        _playbackTimer.Stop();
        StopStripAnimation();
        CancelAudioChannelPreview();
        CancelCandidate();
        ReleaseCurrentPlayer();
        if (IsImageMode) ClearPhotoDocument();
        _clips.Clear();
        ResetHistory();
    }

    private void SetPreviewStatus(string text, bool transient = false, string? revealPath = null)
    {
        _previewStatusTimer?.Stop();
        _previewStatusTimer = null;
        PreviewStatusText.Text = revealPath == null ? text : "";
        PreviewStatusText.IsHitTestVisible = revealPath != null;
        if (revealPath != null)
        {
            var link = new Hyperlink(new Run("Open File Location"));
            link.Click += (_, _) =>
            {
                try { ClipClipGoLauncher.RevealFile(revealPath); }
                catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException)
                {
                    SetPreviewStatus("Windows couldn't open the saved file location.");
                }
            };
            PreviewStatusText.Inlines.Add(link);
            PreviewStatusText.Inlines.Add(new Run($" · {text}"));
        }
        PreviewStatusText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        UpdateStatusTextBounds();
        if (UIElementAutomationPeer.FromElement(PreviewStatusText) is { } peer)
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        if (!transient) return;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _previewStatusTimer = timer;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_previewStatusTimer == timer) SetPreviewStatus("");
        };
        timer.Start();
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) => TogglePlayback();

    private void TogglePlayback()
    {
        if (_clips.Count == 0 || _adjustDragActive) return;

        if (_isPlaying)
        {
            SetPreviewPlaying(false, capturePosition: true);
            return;
        }

        bool restart = _editedPlayhead >= TimelineDuration;
        if (restart || _activeClip == null && _loadingClip == null)
            SeekPreview(restart ? 0 : _editedPlayhead);
        SetPreviewPlaying(true);
    }

    private void SetPreviewPlaying(bool playing, bool capturePosition = false)
    {
        if (playing && (_adjustDragActive || _appendLoading)) return;
        if (playing && _activeClip == null && _loadingClip == null && _speedPreviewJob == null) return;
        _isPlaying = playing;
        // A subsequent Pause keeps the retained picture until an aspect control is used again.
        if (playing && ActiveCropGroup == CropToolGroup.AspectRatio) _showCropPlaybackFrame = true;
        PlayPauseButton.IsChecked = playing;
        UpdatePreviewCropOverlayVisibility();

        if (playing)
        {
            ClearLastSteppedFrame();
            ShowTimestampBubble();
            if (_activeClip != null && _playbackItem != null)
            {
                _activeClip.Play();
                // WPF's first Play can reset a seek made while a newly opened clip was paused.
                _activeClip.Position = TimeSpan.FromSeconds(_playbackItem.SourceTime(_editedPlayhead));
            }
            _playbackTimer.Start();
            UpdateFrameStepButtons();
        }
        else
        {
            ClearLastSteppedFrame();
            _playbackTimer.Stop();
            _activeClip?.Pause();
            if (capturePosition && _activeClip is { } player && _playbackItem is { } clip)
                SetPlayheadFromPlayback(clip.EditedTime(player.Position.TotalSeconds));
            if (!_isDraggingPlayhead && !_timestampFadeTimer.IsEnabled)
                HideTimestampBubbleImmediate();
            UpdateFrameStepButtons();
        }
        RefreshAdjustedPreview();
    }

    private void BeginPreviewScrub()
    {
        if (_clips.Count == 0) return;
        _resumeAfterScrub = _isPlaying;
        if (_isPlaying) SetPreviewPlaying(false);
    }

    private void EndPreviewScrub()
    {
        bool resume = _resumeAfterScrub;
        _resumeAfterScrub = false;
        if (_clips.Count > 0 && resume && _editedPlayhead < TimelineDuration)
            SetPreviewPlaying(true);
    }

    private void SeekPreview(double seconds)
    {
        if (_clips.Count == 0) return;
        bool fromFrameStep = _seekingViaFrameStep;
        if (!fromFrameStep)
            ClearLastSteppedFrame();
        SetPlayheadFromPlayback(seconds);
        seconds = _editedPlayhead;
        if (_isPlaying && seconds >= TimelineDuration)
            SetPreviewPlaying(false);
        var item = fromFrameStep && _lastSteppedFrame is { } stepped
            ? stepped.Clip
            : ClipAt(seconds);
        _requestedPosition = fromFrameStep && _lastSteppedFrame is { } exact &&
                             exact.Clip.FrameTimes is { Length: > 0 } ft &&
                             exact.Index >= 0 && exact.Index < ft.Length
            ? ft[exact.Index]
            : item.SourceTime(seconds);
        bool speedPreview = NeedsSpeedPreview(item);
        int channels = SpeedPreviewChannels;
        if (_playbackItem == item && _speedPreviewJob != null && _speedPreviewRequest == (item.Speed, channels))
            return;
        if (_playbackItem == item && (_activeClip ?? _loadingClip) is { } player &&
            (speedPreview ? player.SourceRate == item.Speed && item.SpeedPreviewChannels == channels : player.SourceRate == 1))
        {
            ClearAdjustedPreview();
            if (_activeClip != null)
            {
                _activeClip.Speed = item.Speed;
                _activeClip.Position = TimeSpan.FromSeconds(_requestedPosition);
            }
            else if (_loadingClip != null)
                _loadingClip.Speed = item.Speed;
            RefreshAdjustedPreview();
            return;
        }
        ReleaseCurrentPlayer();
        _playbackItem = item;
        if (!speedPreview)
            OpenTimelinePlayer(item);
        else if (item.SpeedPreview is { } copy && copy.SourceRate == item.Speed && item.SpeedPreviewChannels == channels)
        {
            _speedPreviewCache.Remove(item);
            _speedPreviewCache.AddLast(item);
            OpenTimelinePlayer(item, copy);
        }
        else if (CompatiblePreview.IsAvailable)
            _ = PrepareSpeedPreviewAsync(item, item.Speed, channels);
        else
        {
            SetPreviewPlaying(false);
            SetPreviewStatus("FFmpeg is required to preview this speed.");
        }
        RefreshFilterTiles();
    }

    private static bool NeedsSpeedPreview(TimelineClip item) => item.Speed is < .5 or > 2;
    private int SpeedPreviewChannels => AudioChannelMode == "Mono" ? 1 : 2;

    private void OpenTimelinePlayer(TimelineClip item, CompatiblePreview? speedCopy = null)
    {
        _loadingClip = CreatePlayer(item, speedCopy);
        UpdatePlaybackLoadingState();
        _loadingClip.Open();
    }

    private async Task PrepareSpeedPreviewAsync(TimelineClip item, double speed, int channels)
    {
        using var job = new CancellationTokenSource();
        _speedPreviewJob = job;
        _speedPreviewRequest = (speed, channels);
        UpdatePlaybackLoadingState();
        SetPreviewStatus(PreparingSpeedPreview);
        try
        {
            var copy = await Task.Run(() => CompatiblePreview.PrepareSpeedAsync(item.OriginalSource.LocalPath,
                speed, channels, job.Token, item.PreviewAudioTrack));
            if (_speedPreviewJob != job)
            {
                copy.Dispose();
                return;
            }
            DisposeSpeedPreview(item);
            item.SpeedPreview = copy;
            item.SpeedPreviewChannels = channels;
            _speedPreviewCache.AddLast(item);
            if (_speedPreviewCache.Count > 2)
                DisposeSpeedPreview(_speedPreviewCache.First!.Value);
            OpenTimelinePlayer(item, copy);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception)
        {
            if (_speedPreviewJob == job)
            {
                SetPreviewPlaying(false);
                SetPreviewStatus("Couldn’t prepare this speed preview.");
            }
            Trace.TraceWarning("Speed preview failed: {0}", error.Message);
        }
        finally
        {
            if (_speedPreviewJob == job) _speedPreviewJob = null;
            UpdatePlaybackLoadingState();
        }
    }

    private void DisposeSpeedPreview(TimelineClip item)
    {
        _speedPreviewCache.Remove(item);
        item.SpeedPreview?.Dispose();
        item.SpeedPreview = null;
    }

    private void OnPlaybackTick(object? sender, EventArgs e)
    {
        if (!_isPlaying || _activeClip == null || _playbackItem == null || _isDraggingPlayhead) return;

        double position = _playbackItem.EditedTime(_activeClip.Position.TotalSeconds);
        if (_playbackItem.End < TimelineDuration && position >= _playbackItem.End)
            AdvanceClip();
        else if (position >= TimelineDuration)
            FinishPreviewPlayback();
        else
            SetPlayheadFromPlayback(position);
    }

    private void OnPreviewClipEnded(PreviewPlayback clip)
    {
        if (clip == _activeClip && _isPlaying)
            AdvanceClip();
    }

    private void AdvanceClip()
    {
        if (_playbackItem is not { } item || item == _clips[^1])
        {
            FinishPreviewPlayback();
            return;
        }
        SeekPreview(item.End);
    }

    private void FinishPreviewPlayback()
    {
        SetPreviewPlaying(false);
        SeekPreview(TimelineDuration);
    }

    private void SetPlayheadFromPlayback(double position)
    {
        _updatingPlayheadFromPlayback = true;
        if (_clips.Count > 0)
        {
            _editedPlayhead = Math.Clamp(position, 0, TimelineDuration);
            position = ToDisplayTime(_editedPlayhead);
        }
        PlayheadSlider.Value = Math.Clamp(position, PlayheadSlider.Minimum, PlayheadSlider.Maximum);
        _updatingPlayheadFromPlayback = false;
    }
}
