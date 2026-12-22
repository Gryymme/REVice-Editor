using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Threading;
using Microsoft.Win32;
using REViceEditor.Controls;

namespace REViceEditor;

public partial class MainWindow
{
    private const string CannotOpenClip = "Couldn’t open this video. Check the file and codec.";
    private const string MissingCodecMessage = "Couldn’t play this video. Windows is missing a decoder.";
    private const string CompatibilityFailed = "Couldn’t play this MKV with compatible audio.";
    private const int WindowsCodecNotFound = unchecked((int)0xC00D109B);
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
    private bool _isPlaying;
    private bool _resumeAfterScrub;
    private bool _updatingPlayheadFromPlayback;

    private void OnOpenVideoClick(object sender, RoutedEventArgs e) => ChooseVideo(false);
    private void OnAddVideoClick(object sender, RoutedEventArgs e) => ChooseVideo(true);

    private void ChooseVideo(bool append)
    {
        string patterns = string.Join(';', SupportedVideoExtensions.Select(extension => $"*{extension}"));
        var picker = new OpenFileDialog
        {
            Title = append ? "Add video" : "Open video",
            Filter = $"Video files ({patterns})|{patterns}",
            FilterIndex = 1,
            CheckFileExists = true,
            Multiselect = false
        };

        if (picker.ShowDialog(this) == true)
            RequestOpen(picker.FileName, append);
    }

    private void OpenPreviewClip(string path) => RequestOpen(path, false);

    private void RequestOpen(string path, bool append)
    {
        CancelCandidate();
        if (!SupportedVideoExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) ||
            !Uri.TryCreate(path, UriKind.Absolute, out var originalSource) || !originalSource.IsFile || originalSource.IsUnc)
        {
            SetPreviewStatus(CannotOpenClip);
            return;
        }

        var item = new TimelineClip(originalSource);
        _candidate = item;
        _appendCandidate = append && _clips.Count > 0;
        StagePreviewClip(item);
        // Prime the left edge without competing with playback preparation for the entire strip.
        if (_candidate == item)
            RequestThumbnails(item, [0]);
    }

    private void StagePreviewClip(TimelineClip item)
    {
        var clip = CreatePlayer(item);
        _pendingClip = clip;
        SetPreviewStatus("Opening video…");
        clip.Open();
    }

    private PreviewPlayback CreatePlayer(TimelineClip item)
    {
        var clip = new PreviewPlayback(item.OriginalSource, item.Compatibility);
        clip.Opened += OnPreviewClipOpened;
        clip.Failed += OnPreviewClipFailed;
        clip.Ended += OnPreviewClipEnded;
        PreviewMediaHost.Children.Add(clip.View);
        return clip;
    }

    private void OnPreviewClipOpened(PreviewPlayback clip)
    {
        if (clip == _loadingClip)
        {
            _loadingClip = null;
            _activeClip = clip;
            clip.View.Visibility = Visibility.Visible;
            if (_isPlaying) clip.Play();
            clip.Position = TimeSpan.FromSeconds(_requestedPosition);
            return;
        }
        if (clip != _pendingClip || _candidate is not { } item) return;
        _candidate = null;
        item.Duration = clip.Duration.TotalSeconds;
        item.TrimEnd = item.Duration;

        if (_appendCandidate)
        {
            ReleaseClip(ref _pendingClip);
            _clips.Add(item);
            RebuildTimeline();
            SetPreviewStatus("");
            return;
        }

        SetPreviewPlaying(false);
        CancelStripScrub();
        _resumeAfterScrub = false;
        _playheadThumb?.CancelDrag();
        ReleaseCurrentPlayer();
        foreach (var old in _clips) DisposeTimelineClip(old);
        _clips.Clear();
        _clips.Add(item);
        _selectedClip = item;
        _editedPlayhead = 0;
        RebuildTimeline();
        _pendingClip = null;
        _activeClip = clip;
        _playbackItem = item;

        clip.View.Visibility = Visibility.Visible;
        ApplyStaticPreviewState(isEmpty: false);
        SeekPreview(0);
        SetTimelineZoom(MinZoom);
        SetPreviewStatus("");
    }

    private void OnPreviewClipFailed(PreviewPlayback clip)
    {
        if (clip == _pendingClip && _candidate is { } item)
        {
            var originalSource = clip.OriginalSource;
            bool missingCodec = clip.DecoderError?.HResult == WindowsCodecNotFound;
            bool usedFallback = clip.UsesCompatibleAudio;
            if (clip.DecoderError is { } error)
                Trace.TraceWarning("Windows preview failed (0x{0:X8}): {1}", error.HResult, error.Message);
            ReleaseClip(ref _pendingClip);

            if (missingCodec && !usedFallback &&
                string.Equals(Path.GetExtension(originalSource.LocalPath), ".mkv", StringComparison.OrdinalIgnoreCase))
            {
                if (CompatiblePreview.IsAvailable)
                {
                    var job = new CancellationTokenSource();
                    _compatiblePreviewJob = job;
                    SetPreviewStatus("Preparing compatible audio…");
                    _ = PrepareCompatiblePreviewAsync(item, job);
                    return;
                }
                else
                {
                    SetPreviewStatus("Couldn’t play this MKV. Windows needs a decoder or the FFmpeg helper.");
                }
            }
            else
            {
                SetPreviewStatus(usedFallback ? CompatibilityFailed : missingCodec ? MissingCodecMessage : CannotOpenClip);
            }
            CancelCandidate();
        }
        else if (clip == _activeClip || clip == _loadingClip)
        {
            SetPreviewPlaying(false);
            _resumeAfterScrub = false;
            ReleaseCurrentPlayer();
            SetPreviewStatus("Playback stopped because Windows couldn’t read the video.");
        }
    }

    private async Task PrepareCompatiblePreviewAsync(TimelineClip item, CancellationTokenSource job)
    {
        CompatiblePreview? preview = null;
        CancellationToken token = job.Token;
        try
        {
            try
            {
                preview = await Task.Run(() => CompatiblePreview.PrepareAsync(item.OriginalSource.LocalPath, token), token)
                    .ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception)
            {
                Trace.TraceWarning("Could not prepare compatible audio: {0}", error.Message);
            }

            await Dispatcher.InvokeAsync(() =>
            {
                if (_compatiblePreviewJob != job) return;
                _compatiblePreviewJob = null;
                if (preview == null)
                {
                    SetPreviewStatus(CompatibilityFailed);
                    CancelCandidate();
                    return;
                }

                item.Compatibility = preview;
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

    private void CancelCandidate()
    {
        CancelCompatiblePreview();
        ReleaseClip(ref _pendingClip);
        if (_candidate is { } item) DisposeTimelineClip(item);
        _candidate = null;
    }

    private void ReleaseCurrentPlayer()
    {
        ReleaseClip(ref _loadingClip);
        ReleaseClip(ref _activeClip);
        _playbackItem = null;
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
        _playbackTimer.Stop();
        StopStripAnimation();
        CancelCandidate();
        ReleaseCurrentPlayer();
        foreach (var item in _clips) DisposeTimelineClip(item);
    }

    private void SetPreviewStatus(string text)
    {
        PreviewStatusText.Text = text;
        if (UIElementAutomationPeer.FromElement(PreviewStatusText) is { } peer)
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) => TogglePlayback();

    private void TogglePlayback()
    {
        if (_clips.Count == 0) return;

        if (_isPlaying)
        {
            SetPreviewPlaying(false);
            if (_activeClip != null && _playbackItem != null)
                SetPlayheadFromPlayback(_playbackItem.Start + Math.Clamp(_activeClip.Position.TotalSeconds -
                    _playbackItem.TrimStart, 0, _playbackItem.Retained));
            return;
        }

        bool restart = _editedPlayhead >= TimelineDuration;
        if (restart || _activeClip == null && _loadingClip == null)
            SeekPreview(restart ? 0 : _editedPlayhead);
        SetPreviewPlaying(true);
    }

    private void SetPreviewPlaying(bool playing)
    {
        _isPlaying = playing;
        PlayPauseButton.IsChecked = playing;

        if (playing)
        {
            ShowTimestampBubble();
            if (_activeClip != null && _playbackItem != null)
            {
                _activeClip.Play();
                // WPF's first Play can reset a seek made while a newly opened clip was paused.
                _activeClip.Position = TimeSpan.FromSeconds(Math.Clamp(
                    _editedPlayhead - _playbackItem.Start + _playbackItem.TrimStart,
                    _playbackItem.TrimStart, _playbackItem.TrimEnd));
            }
            _playbackTimer.Start();
        }
        else
        {
            _playbackTimer.Stop();
            _activeClip?.Pause();
            if (!_isDraggingPlayhead && !_timestampFadeTimer.IsEnabled)
                HideTimestampBubbleImmediate();
        }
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
        SetPlayheadFromPlayback(seconds);
        seconds = _editedPlayhead;
        if (_isPlaying && seconds >= TimelineDuration)
            SetPreviewPlaying(false);
        var item = ClipAt(seconds);
        _requestedPosition = Math.Clamp(seconds - item.Start + item.TrimStart, item.TrimStart, item.TrimEnd);
        if (_playbackItem == item)
        {
            if (_activeClip != null) _activeClip.Position = TimeSpan.FromSeconds(_requestedPosition);
            return;
        }
        ReleaseCurrentPlayer();
        _playbackItem = item;
        _loadingClip = CreatePlayer(item);
        _loadingClip.Open();
    }

    private void OnPlaybackTick(object? sender, EventArgs e)
    {
        if (!_isPlaying || _activeClip == null || _playbackItem == null || _isDraggingPlayhead) return;

        double position = _playbackItem.Start + Math.Max(0, _activeClip.Position.TotalSeconds - _playbackItem.TrimStart);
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
