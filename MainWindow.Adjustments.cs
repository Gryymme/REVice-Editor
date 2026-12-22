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

    private sealed record AdjustedFrame(TimelineClip Clip, double Seconds, string Filter, bool Playing, double? DragValue);
    private static readonly TimeSpan AdjustSampleInterval = TimeSpan.FromMilliseconds(125);
    private const double PlaybackFrameBudget = .55;
    private const double DragSampleBudget = 18;
    private readonly DispatcherTimer _adjustPreviewTimer = new(DispatcherPriority.Background) { Interval = AdjustSampleInterval };
    private AdjustedFrame? _adjustRequest;
    private AdjustedFrame? _displayedAdjustment;
    private CancellationTokenSource? _adjustJob;
    private bool _adjustRefreshPending;
    private long _lastAdjustSample;
    private double? _liveAdjustValue;
    private int _adjustDragDirection;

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

    private void OnAdjustDragPreviewChanged(double? value)
    {
        if (value is { } next && _liveAdjustValue is { } previous && Math.Abs(next - previous) > .05)
        {
            int direction = Math.Sign(next - previous);
            if (_adjustDragDirection != 0 && direction != _adjustDragDirection) CancelAdjustedFrame();
            _adjustDragDirection = direction;
        }
        if (value == null) _adjustDragDirection = 0;
        _liveAdjustValue = value;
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

    private void RefreshAdjustedPreview()
    {
        if (_playbackItem is not { } clip || _activeClip == null)
        {
            ClearAdjustedPreview();
            return;
        }

        string? liveName = _liveAdjustValue.HasValue ? SelectedAdjust : null;
        string filter = AdjustmentFilters.Build(AdjustValues, liveName, _liveAdjustValue.GetValueOrDefault());
        if (filter.Length == 0 || !ExportTools.FfmpegAvailable)
        {
            ClearAdjustedPreview(filter.Length == 0 ? null : "Adjusted preview requires FFmpeg.");
            return;
        }

        bool streaming = _isPlaying || _liveAdjustValue.HasValue;
        _adjustPreviewTimer.IsEnabled = streaming;
        double seconds = AdjustedSourceTime(clip);
        var request = new AdjustedFrame(clip, seconds, filter, _isPlaying, _liveAdjustValue);

        if (_displayedAdjustment is { } displayed &&
            (displayed.Clip != clip || displayed.Playing != request.Playing ||
             Math.Abs(displayed.Seconds - seconds) > (_isPlaying ? PlaybackFrameBudget : .001)))
            HideAdjustedFrame();

        if (_adjustJob != null)
        {
            if (_adjustRequest is { } running &&
                (running.Clip != clip || running.Playing != request.Playing ||
                 !_isPlaying && Math.Abs(running.Seconds - seconds) > .001 ||
                 request.DragValue == null && (running.Filter != filter || running.DragValue.HasValue)))
                CancelAdjustedFrame();
            _adjustRefreshPending = _adjustRequest != request;
            return;
        }
        if (request == _displayedAdjustment || streaming && Stopwatch.GetElapsedTime(_lastAdjustSample) < AdjustSampleInterval) return;

        _lastAdjustSample = Stopwatch.GetTimestamp();
        _adjustRequest = request;
        var job = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        _adjustJob = job;
        _ = RenderAdjustedPreviewAsync(request, job);
    }

    private double AdjustedSourceTime(TimelineClip clip) => _isPlaying && _activeClip != null
        ? Math.Clamp(_activeClip.Position.TotalSeconds, clip.TrimStart, clip.TrimEnd)
        : clip.TrimStart + Math.Clamp(_editedPlayhead - clip.Start, 0, clip.Retained);

    private async Task RenderAdjustedPreviewAsync(AdjustedFrame request, CancellationTokenSource job)
    {
        BitmapSource? bitmap = null;
        string? errorNotice = null;
        try
        {
            CancellationToken token = job.Token;
            bitmap = await Task.Run(async () =>
            {
                string path = request.Clip.OriginalSource.LocalPath;
                byte[] bytes = await ExportTools.RenderAdjustedFrameAsync(path, request.Seconds, request.Filter, token).ConfigureAwait(false);
                if (bytes.Length == 0 && request.Seconds > 0)
                    bytes = await ExportTools.RenderAdjustedFrameAsync(path, Math.Max(0, request.Seconds - .125), request.Filter, token).ConfigureAwait(false);
                if (bytes.Length == 0) throw new InvalidDataException("The source returned no video frame.");
                using var stream = new MemoryStream(bytes);
                var frame = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                frame.Freeze();
                return frame;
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
            await Dispatcher.InvokeAsync(() => FinishAdjustedFrame(request, job, bitmap, errorNotice));
        }
        catch (OperationCanceledException) when (Dispatcher.HasShutdownStarted) { }
        finally { job.Dispose(); }
    }

    private void FinishAdjustedFrame(AdjustedFrame request, CancellationTokenSource job, BitmapSource? bitmap, string? errorNotice)
    {
        bool current = _adjustRequest == request && _playbackItem == request.Clip && _isPlaying == request.Playing;
        _adjustJob = null;
        _adjustRequest = null;
        bool refresh = _adjustRefreshPending;
        _adjustRefreshPending = false;
        if (current && errorNotice != null)
        {
            ClearAdjustedPreview(errorNotice);
            return;
        }

        bool matchingDrag = request.DragValue is { } sampled
            ? _liveAdjustValue is { } latest && Math.Abs(latest - sampled) <= DragSampleBudget
            : !_liveAdjustValue.HasValue;
        double maxAge = _isPlaying ? PlaybackFrameBudget : .001;
        if (current && matchingDrag && bitmap != null && !job.IsCancellationRequested &&
            Math.Abs(AdjustedSourceTime(request.Clip) - request.Seconds) <= maxAge)
        {
            _displayedAdjustment = request;
            AdjustedPreviewImage.Source = bitmap;
            AdjustedPreviewImage.Visibility = Visibility.Visible;
            SetAdjustedPreviewNotice(null);
        }
        if (refresh) RefreshAdjustedPreview();
    }

    private void CancelAdjustedFrame()
    {
        _adjustRequest = null;
        _adjustJob?.Cancel();
    }

    private void ClearAdjustedPreview(string? notice = null)
    {
        CancelAdjustedFrame();
        _adjustRefreshPending = false;
        _adjustPreviewTimer.Stop();
        HideAdjustedFrame();
        SetAdjustedPreviewNotice(notice);
    }

    private void HideAdjustedFrame()
    {
        _displayedAdjustment = null;
        AdjustedPreviewImage.Visibility = Visibility.Collapsed;
        AdjustedPreviewImage.Source = null;
    }

    private void SetAdjustedPreviewNotice(string? notice)
    {
        AdjustedPreviewNotice.Text = notice ?? "";
        AdjustedPreviewNotice.Visibility = notice == null ? Visibility.Collapsed : Visibility.Visible;
    }
}
