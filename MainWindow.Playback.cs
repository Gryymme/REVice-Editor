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
    private CancellationTokenSource? _compatiblePreviewJob;
    private bool _isPlaying;
    private bool _resumeAfterScrub;
    private bool _updatingPlayheadFromPlayback;

    private void OnOpenVideoClick(object sender, RoutedEventArgs e)
    {
        string patterns = string.Join(';', SupportedVideoExtensions.Select(extension => $"*{extension}"));
        var picker = new OpenFileDialog
        {
            Title = "Open video",
            Filter = $"Video files ({patterns})|{patterns}",
            FilterIndex = 1,
            CheckFileExists = true,
            Multiselect = false
        };

        if (picker.ShowDialog(this) == true)
            OpenPreviewClip(picker.FileName);
    }

    private void OpenPreviewClip(string path)
    {
        CancelCompatiblePreview();
        ReleaseClip(ref _pendingClip);
        if (!SupportedVideoExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) ||
            !Uri.TryCreate(path, UriKind.Absolute, out var originalSource) || !originalSource.IsFile || originalSource.IsUnc)
        {
            SetPreviewStatus(CannotOpenClip);
            return;
        }

        StagePreviewClip(originalSource);
    }

    private void StagePreviewClip(Uri originalSource, CompatiblePreview? compatiblePreview = null)
    {
        // A candidate gets its own element so queued media events carry the identity of the source.
        var clip = new PreviewPlayback(originalSource, compatiblePreview);
        _pendingClip = clip;
        clip.Opened += OnPreviewClipOpened;
        clip.Failed += OnPreviewClipFailed;
        clip.Ended += OnPreviewClipEnded;
        PreviewMediaHost.Children.Add(clip.View);
        SetPreviewStatus("Opening video…");
        clip.Open();
    }

    private void OnPreviewClipOpened(PreviewPlayback clip)
    {
        if (clip != _pendingClip) return;

        SetPreviewPlaying(false);
        _resumeAfterScrub = false;
        _playheadThumb?.CancelDrag();
        ReleaseClip(ref _activeClip);
        _pendingClip = null;
        _activeClip = clip;

        clip.View.Visibility = Visibility.Visible;
        ApplyStaticPreviewState(isEmpty: false);
        SetTrimRange(0, 1);
        SetTimelineZoom(MinZoom);
        SetPlayheadFromPlayback(0);
        clip.Position = TimeSpan.Zero;
        SetPreviewStatus("");
        StartClipThumbnails(clip);
    }

    private void OnPreviewClipFailed(PreviewPlayback clip)
    {
        if (clip == _pendingClip)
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
                    _ = PrepareCompatiblePreviewAsync(originalSource, job);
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
        }
        else if (clip == _activeClip)
        {
            SetPreviewPlaying(false);
            _resumeAfterScrub = false;
            _playheadThumb?.CancelDrag();
            ClearClipThumbnails();
            ReleaseClip(ref _activeClip);
            ApplyStaticPreviewState(isEmpty: true);
            SetPreviewStatus("Playback stopped because Windows couldn’t read the video.");
        }
    }

    private async Task PrepareCompatiblePreviewAsync(Uri originalSource, CancellationTokenSource job)
    {
        CompatiblePreview? preview = null;
        CancellationToken token = job.Token;
        try
        {
            try
            {
                preview = await Task.Run(() => CompatiblePreview.PrepareAsync(originalSource.LocalPath, token), token)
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
                    return;
                }

                StagePreviewClip(originalSource, preview);
                preview = null;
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
        CancelCompatiblePreview();
        ClearClipThumbnails();
        ReleaseClip(ref _pendingClip);
        ReleaseClip(ref _activeClip);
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
        if (_activeClip == null) return;

        if (_isPlaying)
        {
            SetPreviewPlaying(false);
            SetPlayheadFromPlayback(_activeClip.Position.TotalSeconds);
            return;
        }

        if (PlayheadSlider.Value >= PlayheadSlider.Maximum)
        {
            SetPlayheadFromPlayback(PlayheadSlider.Minimum);
            SeekPreview(PlayheadSlider.Minimum);
        }
        SetPreviewPlaying(true);
    }

    private void SetPreviewPlaying(bool playing)
    {
        _isPlaying = playing;
        PlayPauseButton.IsChecked = playing;

        if (playing)
        {
            _activeClip?.Play();
            _playbackTimer.Start();
        }
        else
        {
            _playbackTimer.Stop();
            _activeClip?.Pause();
        }
    }

    private void BeginPreviewScrub()
    {
        if (_activeClip == null) return;
        _resumeAfterScrub = _isPlaying;
        if (_isPlaying) SetPreviewPlaying(false);
    }

    private void EndPreviewScrub()
    {
        bool resume = _resumeAfterScrub;
        _resumeAfterScrub = false;
        if (_activeClip != null && resume && PlayheadSlider.Value < PlayheadSlider.Maximum)
            SetPreviewPlaying(true);
    }

    private void SeekPreview(double seconds)
    {
        if (_activeClip == null) return;
        if (_isPlaying && seconds >= PlayheadSlider.Maximum)
            SetPreviewPlaying(false);
        _activeClip.Position = TimeSpan.FromSeconds(seconds);
    }

    private void OnPlaybackTick(object? sender, EventArgs e)
    {
        if (!_isPlaying || _activeClip == null || _isDraggingPlayhead) return;

        double position = _activeClip.Position.TotalSeconds;
        double trimEnd = PlayheadSlider.Maximum;
        if (position >= trimEnd)
            FinishPreviewPlayback();
        else
            SetPlayheadFromPlayback(position);
    }

    private void OnPreviewClipEnded(PreviewPlayback clip)
    {
        if (clip == _activeClip && _isPlaying)
            FinishPreviewPlayback();
    }

    private void FinishPreviewPlayback()
    {
        SetPreviewPlaying(false);
        SetPlayheadFromPlayback(PlayheadSlider.Maximum);
        SeekPreview(PlayheadSlider.Maximum);
    }

    private void SetPlayheadFromPlayback(double position)
    {
        _updatingPlayheadFromPlayback = true;
        PlayheadSlider.Value = Math.Clamp(position, PlayheadSlider.Minimum, PlayheadSlider.Maximum);
        _updatingPlayheadFromPlayback = false;
    }
}
