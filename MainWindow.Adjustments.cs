using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using REViceEditor.Export;

namespace REViceEditor;

public partial class MainWindow
{
    public Dictionary<string, double> AdjustValues { get; private set; } = AdjustmentFilters.NewValues();

    private sealed record AdjustedFrame(TimelineClip Clip, double Seconds, string Filter, bool Playing, double? DragValue, int DragRevision);
    private sealed record PausedAdjustmentFrame(TimelineClip Clip, double Seconds, byte[] Bytes, bool IsCaptured);
    private static readonly TimeSpan AdjustSampleInterval = TimeSpan.FromMilliseconds(125);
    private const double PlaybackFrameBudget = .55;
    private const double DragSampleBudget = 18;
    private readonly DispatcherTimer _adjustPreviewTimer = new(DispatcherPriority.Background) { Interval = AdjustSampleInterval };
    private AdjustedFrame? _desiredAdjustment;
    private AdjustedFrame? _adjustRequest;
    private AdjustedFrame? _displayedAdjustment;
    private PausedAdjustmentFrame? _pausedAdjustSourceFrame;
    private CancellationTokenSource? _adjustJob;
    private long _lastAdjustSample;
    private bool _adjustDragActive;
    private double? _liveVideoRulerValue;
    private bool _filterIntensityDrag;
    private int _adjustDragDirection;
    private int _adjustDragRevision;

    private void SyncAdjustRuler()
    {
        if (SelectedAdjust.Length == 0) return;
        AdjustRulerSlider.CancelDrag();
        bool suppressed = _suppressSliderCallback;
        _suppressSliderCallback = true;
        try
        {
            AdjustRulerSlider.Minimum = AdjustmentFilters.Minimum(SelectedAdjust);
            AdjustRulerSlider.Maximum = 100;
            AdjustRulerSlider.TickStep = 1;
            AdjustRulerSlider.MajorEveryTicks = 10;
            AdjustRulerSlider.Value = AdjustValues[SelectedAdjust];
        }
        finally { _suppressSliderCallback = suppressed; }
    }

    private void OnVideoRulerDragStarted(bool filterIntensity)
    {
        _adjustDragActive = true;
        _filterIntensityDrag = filterIntensity;
        _adjustDragRevision++;
        _lastAdjustSample = 0;
        PlayPauseButton.IsEnabled = false;
        if (_isPlaying) SetPreviewPlaying(false, capturePosition: true);

        // Capture the exact frame currently displayed by MediaElement before applying adjustments,
        // preventing FFmpeg -ss from jumping forward by a frame relative to the Windows decoder.
        if (!filterIntensity && _playbackItem is { } clip && _activeClip != null)
        {
            double seconds = AdjustedSourceTime(clip);
            if (_pausedAdjustSourceFrame == null || _pausedAdjustSourceFrame.Clip != clip ||
                Math.Abs(_pausedAdjustSourceFrame.Seconds - seconds) > .001)
            {
                _pausedAdjustSourceFrame = CapturePausedAdjustFrame(clip, seconds);
            }
        }
    }

    private PausedAdjustmentFrame? CapturePausedAdjustFrame(TimelineClip clip, double seconds)
    {
        if (_activeClip?.View is not { } view || view.Opacity < 0.99) return null;
        double w = view.ActualWidth;
        double h = view.ActualHeight;
        if (w < 2 || h < 2) return null;

        double maxDim = 960.0;
        double scale = w > maxDim ? maxDim / w : 1.0;
        int pw = Math.Max(2, (int)Math.Round(w * scale));
        int ph = Math.Max(2, (int)Math.Round(h * scale));
        pw -= pw % 2;
        ph -= ph % 2;

        var brush = new System.Windows.Media.VisualBrush(view) { Stretch = System.Windows.Media.Stretch.Uniform };
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
            dc.DrawRectangle(brush, null, new Rect(0, 0, pw, ph));
        var rtb = new RenderTargetBitmap(pw, ph, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();

        using var ms = new MemoryStream();
        var encoder = new BmpBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        encoder.Save(ms);
        return new PausedAdjustmentFrame(clip, seconds, ms.ToArray(), IsCaptured: true);
    }

    private void OnVideoRulerDragPreviewChanged(double? value)
    {
        if (value == null)
        {
            _adjustDragActive = false;
            _adjustDragDirection = 0;
            PlayPauseButton.IsEnabled = _clips.Count > 0;
        }

        if (value is { } next)
        {
            double committed = _filterIntensityDrag ? CommittedFilterIntensity : AdjustValues.GetValueOrDefault(SelectedAdjust);
            double delta = next - (_liveVideoRulerValue ?? committed);
            if (Math.Abs(delta) > .05)
            {
                int direction = Math.Sign(delta);
                if (_adjustDragDirection != 0 && direction != _adjustDragDirection) _adjustDragRevision++;
                _adjustDragDirection = direction;
            }
        }
        _liveVideoRulerValue = value;
        RefreshAdjustedPreview();
    }

    private void OnAdjustRulerKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.D0 or Key.NumPad0)) return;
        AdjustRulerSlider.CancelDrag();
        AdjustRulerSlider.Value = 0;
        e.Handled = true;
    }

    private void ResetProjectAdjustments()
    {
        AdjustValues = AdjustmentFilters.NewValues();
        SyncAdjustRuler();
    }

    private void ResetAdjustEdits()
    {
        if ((!HasTimelineClips && _photo == null) || _restoringHistory) return;
        AdjustRulerSlider.CancelDrag();
        if (AdjustValues.Values.All(value => value == 0)) return;

        RecordCurrentStateForUndo();
        ResetProjectAdjustments();
        CancelAdjustedFrame();
        RefreshAdjustedPreview();
    }

    private void RefreshAdjustedPreview()
    {
        if (IsMainMenuOpen) MenuSaveFrameButton.IsEnabled = CanCaptureVideoFrame;
        UpdateFilterPreviewEffect();
        SyncCropClip();
        UpdateCropPreviewEffect();
        if (_photo is { } photo)
        {
            RefreshPhotoAdjustment(photo);
            return;
        }
        if (_playbackItem is not { } clip || _activeClip == null)
        {
            ClearAdjustedPreview();
            return;
        }

        string? liveName = !_filterIntensityDrag && _liveVideoRulerValue.HasValue ? SelectedAdjust : null;
        string filter = AdjustmentFilters.Build(AdjustValues, liveName, _liveVideoRulerValue.GetValueOrDefault());
        double seconds = AdjustedSourceTime(clip);
        if (_pausedAdjustSourceFrame is { } cached && (_isPlaying || cached.Clip != clip || Math.Abs(cached.Seconds - seconds) > .001))
            _pausedAdjustSourceFrame = null;
        if (!_isPlaying && _pausedAdjustSourceFrame == null && filter.Length > 0)
            _pausedAdjustSourceFrame = CapturePausedAdjustFrame(clip, seconds);
        if (_adjustRequest is { } running &&
            (running.Clip != clip || running.Playing != _isPlaying || !_isPlaying && running.Seconds != seconds))
            CancelAdjustedFrame();

        if (filter.Length == 0)
        {
            _desiredAdjustment = null;
            _adjustPreviewTimer.Stop();
            HideAdjustedFrame();
            SetAdjustedPreviewNotice(null);
            RefreshFilterTiles();
            return;
        }
        if (!ExportTools.FfmpegAvailable)
        {
            ClearAdjustedPreview("Adjusted preview requires FFmpeg.");
            return;
        }

        double? dragValue = _filterIntensityDrag ? null : _liveVideoRulerValue;
        bool streaming = _isPlaying || _adjustDragActive && dragValue.HasValue;
        _adjustPreviewTimer.IsEnabled = streaming;
        var request = new AdjustedFrame(clip, seconds, filter, _isPlaying, dragValue, _adjustDragRevision);
        _desiredAdjustment = request;
        RefreshFilterTiles();

        if (_displayedAdjustment is { } displayed &&
            (displayed.Clip != clip || displayed.Playing != request.Playing ||
             Math.Abs(displayed.Seconds - seconds) > (_isPlaying ? PlaybackFrameBudget : .001)))
            HideAdjustedFrame();

        if (!_isPlaying && _displayedAdjustment is { } visible && visible.Seconds == seconds && visible.Filter == filter)
            _displayedAdjustment = request;

        if (_adjustJob != null || request == _displayedAdjustment ||
            streaming && Stopwatch.GetElapsedTime(_lastAdjustSample) < AdjustSampleInterval) return;

        _lastAdjustSample = Stopwatch.GetTimestamp();
        _adjustRequest = request;
        var job = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        _adjustJob = job;
        _ = RenderAdjustedPreviewAsync(request, job, _pausedAdjustSourceFrame);
    }

    private double AdjustedSourceTime(TimelineClip clip) => _isPlaying && _activeClip != null
        ? Math.Clamp(_activeClip.Position.TotalSeconds, clip.TrimStart, clip.TrimEnd)
        : clip.SourceTime(_editedPlayhead);

    private async Task RenderAdjustedPreviewAsync(AdjustedFrame request, CancellationTokenSource job, PausedAdjustmentFrame? sourceFrame)
    {
        BitmapSource? bitmap = null;
        string? errorNotice = null;
        try
        {
            CancellationToken token = job.Token;
            bitmap = await Task.Run(async () =>
            {
                string path = request.Clip.OriginalSource.LocalPath;
                byte[] bytes;
                if (request.Playing)
                {
                    bytes = await ExportTools.RenderAdjustedFrameAsync(path, request.Seconds, request.Filter, token).ConfigureAwait(false);
                    if (bytes.Length == 0 && request.Seconds > 0)
                        bytes = await ExportTools.RenderAdjustedFrameAsync(path, Math.Max(0, request.Seconds - .125), request.Filter, token).ConfigureAwait(false);
                }
                else
                {
                    sourceFrame ??= new(request.Clip, request.Seconds,
                        await ExportTools.DecodeAdjustmentSourceFrameAsync(path, request.Seconds, token).ConfigureAwait(false),
                        IsCaptured: false);
                    bytes = sourceFrame.IsCaptured
                        ? await ExportTools.RenderCapturedAdjustedFrameAsync(sourceFrame.Bytes, request.Filter, token).ConfigureAwait(false)
                        : await ExportTools.RenderCachedAdjustedFrameAsync(sourceFrame.Bytes, request.Filter, token).ConfigureAwait(false);
                    if (bytes.Length == 0 && request.Seconds > 0 && !sourceFrame.IsCaptured)
                    {
                        sourceFrame = new(request.Clip, request.Seconds,
                            await ExportTools.DecodeAdjustmentSourceFrameAsync(path, Math.Max(0, request.Seconds - .125), token).ConfigureAwait(false),
                            IsCaptured: false);
                        bytes = await ExportTools.RenderCachedAdjustedFrameAsync(sourceFrame.Bytes, request.Filter, token).ConfigureAwait(false);
                    }
                }
                if (bytes.Length == 0) throw new InvalidDataException("The source returned no video frame.");
                return DecodePreviewBitmap(bytes);
            }, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested)
        {
            errorNotice = "Adjusted preview timed out.";
        }
        catch (Exception error) when (error is IOException or InvalidDataException or FormatException or NotSupportedException or UnauthorizedAccessException or Win32Exception)
        {
            Trace.TraceWarning("Could not render adjusted preview: {0}", error.Message);
            errorNotice = "Couldn’t render the adjusted frame.";
        }
        try
        {
            await Dispatcher.InvokeAsync(() => FinishAdjustedFrame(request, job, bitmap, sourceFrame, errorNotice));
        }
        catch (OperationCanceledException) when (Dispatcher.HasShutdownStarted) { }
        finally { job.Dispose(); }
    }

    private void FinishAdjustedFrame(AdjustedFrame request, CancellationTokenSource job, BitmapSource? bitmap,
        PausedAdjustmentFrame? sourceFrame, string? errorNotice)
    {
        bool current = _adjustRequest == request && _playbackItem == request.Clip && _isPlaying == request.Playing;
        var desired = _desiredAdjustment;
        _adjustJob = null;
        _adjustRequest = null;
        if (current && request == desired && errorNotice != null)
        {
            ClearAdjustedPreview(errorNotice);
            return;
        }

        double maxAge = _isPlaying ? PlaybackFrameBudget : .001;
        if (current && bitmap != null && !job.IsCancellationRequested &&
            Math.Abs(AdjustedSourceTime(request.Clip) - request.Seconds) <= maxAge)
        {
            if (sourceFrame != null) _pausedAdjustSourceFrame = sourceFrame;
            bool matchesValue = request.DragValue is { } sampled
                ? desired?.DragValue is { } latest && desired.DragRevision == request.DragRevision && Math.Abs(latest - sampled) <= DragSampleBudget
                : desired != null && desired.DragValue == null && desired.Filter == request.Filter;
            if (matchesValue)
            {
                _displayedAdjustment = request;
                AdjustedPreviewImage.Source = bitmap;
                AdjustedPreviewImage.Visibility = Visibility.Visible;
                if (_activeClip != null && !request.Playing)
                    _activeClip.View.Opacity = 0;
                SetAdjustedPreviewNotice(null);
            }
        }
        // A seek can cancel a render and request the same frame and settings again.
        if (desired != null && (!current || desired != request)) RefreshAdjustedPreview();
        else RefreshFilterTiles();
    }

    private static BitmapSource DecodePreviewBitmap(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        frame.Freeze();
        return frame;
    }

    private void CancelAdjustedFrame()
    {
        _adjustRequest = null;
        _adjustJob?.Cancel();
    }

    private void ClearAdjustedPreview(string? notice = null)
    {
        CancelAdjustedFrame();
        _desiredAdjustment = null;
        _pausedAdjustSourceFrame = null;
        InvalidateFilterTiles();
        SetFilterThumbnailsLoading(_isPlaying && _clips.Count > 0);
        _adjustPreviewTimer.Stop();
        HideAdjustedFrame();
        SetAdjustedPreviewNotice(notice);
    }

    private void HideAdjustedFrame()
    {
        _displayedAdjustment = null;
        AdjustedPreviewImage.Visibility = Visibility.Collapsed;
        AdjustedPreviewImage.Source = null;
        if (_activeClip != null) _activeClip.View.Opacity = 1;
    }

    private void SetAdjustedPreviewNotice(string? notice)
    {
        AdjustedPreviewNotice.Text = notice ?? "";
        AdjustedPreviewNotice.Visibility = notice == null ? Visibility.Collapsed : Visibility.Visible;
    }
}
