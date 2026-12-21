using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Threading;
using Microsoft.Win32;
using REViceEditor.Controls;

namespace REViceEditor;

public partial class MainWindow
{
    private const string CannotOpenClip = "Couldn’t open this video. Choose a readable H.264 MP4.";

    private readonly DispatcherTimer _playbackTimer = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private PreviewPlayback? _pendingClip;
    private PreviewPlayback? _activeClip;
    private bool _isPlaying;
    private bool _resumeAfterScrub;
    private bool _updatingPlayheadFromPlayback;

    private void OnOpenVideoClick(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Title = "Open video",
            Filter = "MP4 video (*.mp4)|*.mp4",
            CheckFileExists = true,
            Multiselect = false
        };

        if (picker.ShowDialog(this) == true)
            OpenPreviewClip(picker.FileName);
    }

    private void OpenPreviewClip(string path)
    {
        ReleaseClip(ref _pendingClip);
        if (!string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase) ||
            !Uri.TryCreate(path, UriKind.Absolute, out var source) || !source.IsFile || source.IsUnc)
        {
            SetPreviewStatus(CannotOpenClip);
            return;
        }

        // A candidate gets its own element so queued media events carry the identity of the source.
        var clip = new PreviewPlayback();
        _pendingClip = clip;
        clip.Opened += OnPreviewClipOpened;
        clip.Failed += OnPreviewClipFailed;
        clip.Ended += OnPreviewClipEnded;
        PreviewMediaHost.Children.Add(clip.View);
        SetPreviewStatus("Opening video…");
        clip.Open(source);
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

        SamplePreviewImage.Visibility = Visibility.Collapsed;
        FilmstripThumbnails.Visibility = Visibility.Collapsed;
        ClipPlaceholderTrack.Visibility = Visibility.Visible;
        clip.View.Visibility = Visibility.Visible;
        ApplyStaticPreviewState(isEmpty: false);
        SetTrimRange(0, 1);
        SetTimelineZoom(MinZoom);
        SetPlayheadFromPlayback(0);
        clip.Position = TimeSpan.Zero;
        SetPreviewStatus("");
    }

    private void OnPreviewClipFailed(PreviewPlayback clip)
    {
        if (clip == _pendingClip)
        {
            ReleaseClip(ref _pendingClip);
            SetPreviewStatus(CannotOpenClip);
        }
        else if (clip == _activeClip)
        {
            SetPreviewPlaying(false);
            _resumeAfterScrub = false;
            _playheadThumb?.CancelDrag();
            ReleaseClip(ref _activeClip);
            ApplyStaticPreviewState(isEmpty: true);
            SetPreviewStatus("Playback stopped because Windows couldn’t read the video.");
        }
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
        ReleaseClip(ref _pendingClip);
        ReleaseClip(ref _activeClip);
    }

    private void SetPreviewStatus(string text)
    {
        PreviewStatusText.Text = text;
        if (UIElementAutomationPeer.FromElement(PreviewStatusText) is { } peer)
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e)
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
