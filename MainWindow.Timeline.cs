using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using REViceEditor.Controls;
using REViceEditor.Export;

namespace REViceEditor;

public partial class MainWindow
{
    private sealed class TimelineClip(Uri originalSource)
    {
        public Uri OriginalSource { get; } = originalSource;
        public CropState Crop { get; set; } = CropState.Default;
        public int VideoWidth { get; set; }
        public int VideoHeight { get; set; }
        public double Duration { get; set; }
        public double TrimStart { get; set; }
        public double TrimEnd { get; set; }
        public double Speed { get; set; } = 1;
        public double Retained => (TrimEnd - TrimStart) / Speed;
        public double Start { get; set; }
        public double End => Start + Retained;
        public double SourceTime(double editedTime) => Math.Clamp(TrimStart + (editedTime - Start) * Speed, TrimStart, TrimEnd);
        public double EditedTime(double sourceTime) => Start + (Math.Clamp(sourceTime, TrimStart, TrimEnd) - TrimStart) / Speed;
        public double ShownStart { get; set; }
        public double ShownEnd { get; set; }
        public double VisualBefore { get; set; }
        public double VisualAfter { get; set; }
        public double VisualTrimStart { get; set; }
        public double VisualTrimEnd { get; set; }
        public double StripLeft { get; set; }
        public double StripWidth { get; set; }
        public double StripRight => StripLeft + StripWidth;
        public CompatiblePreview? Compatibility { get; set; }
        public CompatiblePreview.AudioTrack? PreviewAudioTrack { get; set; }
        public SourceInfo? PreviewSourceInfo { get; set; }
        public bool PreviewPreparationWasAudioSelection { get; set; }
        public CompatiblePreview? StereoPreview { get; set; }
        public CompatiblePreview? MonoPreview { get; set; }
        public CompatiblePreview? SpeedPreview { get; set; }
        public int SpeedPreviewChannels { get; set; }
        public double[]? FrameTimes { get; set; }
        public bool FrameTimesFailed { get; set; }
        public CancellationTokenSource? FrameTimesJob { get; set; }
        public Task<double[]?>? FrameTimesTask { get; set; }
        public BitmapSource?[] Frames { get; } = new BitmapSource?[VideoThumbnailReader.SlotCount];
        public HashSet<int> Attempted { get; } = [];
        public CancellationTokenSource? ThumbnailJob { get; set; }
        public int[] Slots { get; set; } = [];
        public ImageBrush[] TileBrushes { get; set; } = [];
        public Border[] TileViews { get; set; } = [];
        public UniformGrid? Filmstrip { get; set; }
        public Grid? Strip { get; set; }
    }

    private readonly List<TimelineClip> _clips = [];
    private TimelineClip? _selectedClip;
    private double TimelineDuration => _clips.Count == 0 ? 0 : _clips[^1].End;
    private double DisplayDuration { get; set; }
    private double _editedPlayhead;
    private bool _stripScrub;
    private bool _stripMoved;
    private Point _stripPress;
    private EventHandler? _stripAnimation;

    private TimelineClip ClipAt(double seconds) => _clips.FirstOrDefault(clip => seconds < clip.End) ?? _clips[^1];
    private double _filmstripScale;
    private double SourceStripScale(TimelineClip clip) => _filmstripScale / clip.Speed;

    private TimelineClip StripAt(double x)
    {
        for (int i = 0; i < _clips.Count - 1; i++)
            if (x < (_clips[i].StripRight + _clips[i + 1].StripLeft) / 2) return _clips[i];
        return _clips[^1];
    }

    private double ToDisplayTime(double seconds)
    {
        var clip = ClipAt(seconds);
        double local = clip.SourceTime(seconds);
        double first = _clips[0].StripLeft;
        double x = clip.StripLeft + Math.Clamp(local - clip.ShownStart, 0, clip.ShownEnd - clip.ShownStart) * SourceStripScale(clip);
        return (x - first) * DisplayDuration / Math.Max(1, _clips[^1].StripRight - first);
    }

    private void SeekDisplayTime(double display)
    {
        if (_clips.Count == 0) return;
        double first = _clips[0].StripLeft;
        double x = first + display / DisplayDuration * (_clips[^1].StripRight - first);
        SeekStripPosition(StripAt(x), x);
    }

    private void SeekStripPosition(TimelineClip clip, double x)
    {
        double local = clip.ShownStart + (x - clip.StripLeft) / SourceStripScale(clip);
        SeekPreview(clip.EditedTime(local));
    }

    private void RebuildTimeline()
    {
        _trimDragHandle?.CancelDrag();
        StopStripAnimation();
        _selectedClip ??= _clips.FirstOrDefault();
        RecalculateClipStarts();
        int seams = _clips.Count - 1;
        for (int i = 0; i < _clips.Count; i++)
        {
            var clip = _clips[i];
            clip.ShownStart = clip == _selectedClip ? 0 : clip.TrimStart;
            clip.ShownEnd = clip == _selectedClip ? clip.Duration : clip.TrimEnd;
            clip.VisualBefore = clip == _selectedClip ? HandleWidth : 0;
            clip.VisualAfter = clip == _selectedClip ? HandleWidth : 0;
            clip.VisualTrimStart = clip.TrimStart;
            clip.VisualTrimEnd = clip.TrimEnd;
        }
        RebuildThumbnailStrips();
        UpdateTrimVisuals();
        QueueVisibleThumbnails();
        UpdateClipSelection();
    }

    private void RecalculateClipStarts()
    {
        double start = 0;
        foreach (var clip in _clips)
        {
            clip.Start = start;
            start = clip.End;
        }
    }

    private void LayoutClipStrips(double width)
    {
        int seams = _clips.Count - 1;
        double room = Math.Max(1, width - 2 * HandleWidth);
        double gap = seams == 0 ? 0 : Math.Min(ClipGap, room / (4 * seams));
        DisplayDuration = _clips.Sum(clip => (clip.ShownEnd - clip.ShownStart) / clip.Speed);
        _filmstripScale = (room - seams * gap) / DisplayDuration;
        double x = 0;
        for (int i = 0; i < _clips.Count; i++)
        {
            var item = _clips[i];
            double before = item.VisualBefore;
            double after = item.VisualAfter + (i < seams ? gap : 0);
            item.StripLeft = x + before;
            item.StripWidth = (item.ShownEnd - item.ShownStart) * SourceStripScale(item);
            double column = before + item.StripWidth + after;
            item.Strip!.Margin = new Thickness(before, 0, after, 0);
            ClipThumbnails.ColumnDefinitions[i].Width = new GridLength(column);
            x += column;
        }
    }

    private static void CropStrip(TimelineClip clip)
    {
        if (clip.Strip is not { } strip || clip.Filmstrip is not { } images) return;
        double scale = strip.ActualWidth / Math.Max(.001, clip.ShownEnd - clip.ShownStart);
        images.Width = clip.Duration * scale;
        Canvas.SetLeft(images, -clip.ShownStart * scale);
    }

    private void SelectClip(TimelineClip clip)
    {
        if (_selectedClip == clip) return;
        var from = CaptureClipVisuals();
        StopStripAnimation();
        _selectedClip = clip;
        UpdateClipSelection();
        AnimateTimelineTransition(from);
    }

    private void SelectAdjacentClip(int direction)
    {
        if (_clips.Count == 0 || _selectedClip == null || direction == 0) return;
        int idx = _clips.IndexOf(_selectedClip);
        if (idx < 0) return;
        int targetIdx = idx + (direction < 0 ? -1 : 1);
        if (targetIdx < 0 || targetIdx >= _clips.Count) return;
        var target = _clips[targetIdx];
        SelectClip(target);
        EnsureClipVisibleInViewport(target);
    }

    private void EnsureClipVisibleInViewport(TimelineClip clip)
    {
        if (TimelineScrollViewer.ScrollableWidth <= 0) return;
        double pad = HandleWidth + 8;
        double left = Math.Max(0, clip.StripLeft - pad);
        double right = clip.StripRight + pad;
        double viewLeft = TimelineScrollViewer.HorizontalOffset;
        double viewRight = viewLeft + TimelineScrollViewer.ViewportWidth;
        if (left < viewLeft)
            TimelineScrollViewer.ScrollToHorizontalOffset(Math.Clamp(left, 0, TimelineScrollViewer.ScrollableWidth));
        else if (right > viewRight)
            TimelineScrollViewer.ScrollToHorizontalOffset(Math.Clamp(right - TimelineScrollViewer.ViewportWidth, 0, TimelineScrollViewer.ScrollableWidth));
    }

    private readonly record struct ClipVisualState(double ShownStart, double ShownEnd, double Before, double After, double TrimStart, double TrimEnd);

    private Dictionary<TimelineClip, ClipVisualState> CaptureClipVisuals() =>
        _clips.ToDictionary(
            c => c,
            c => new ClipVisualState(c.ShownStart, c.ShownEnd, c.VisualBefore, c.VisualAfter, c.VisualTrimStart, c.VisualTrimEnd));

    private void AnimateTimelineTransition(Dictionary<TimelineClip, ClipVisualState> from)
    {
        StopStripAnimation();
        var targets = _clips.Select(item =>
        {
            var start = from.TryGetValue(item, out var f)
                ? f
                : new ClipVisualState(item.ShownStart, item.ShownEnd, item.VisualBefore, item.VisualAfter, item.VisualTrimStart, item.VisualTrimEnd);
            double targetShownStart = item == _selectedClip ? 0 : item.TrimStart;
            double targetShownEnd = item == _selectedClip ? item.Duration : item.TrimEnd;
            double targetPad = item == _selectedClip ? HandleWidth : 0;
            return (Item: item, From: start, TargetShownStart: targetShownStart, TargetShownEnd: targetShownEnd, TargetPad: targetPad);
        }).ToArray();

        UpdateTrimVisuals();
        var clock = Stopwatch.StartNew();
        _stripAnimation = (_, _) =>
        {
            double t = Math.Clamp(clock.Elapsed.TotalMilliseconds / 160.0, 0, 1);
            double eased = 1 - Math.Pow(1 - t, 3);
            foreach (var entry in targets)
            {
                var item = entry.Item;
                item.ShownStart = entry.From.ShownStart + (entry.TargetShownStart - entry.From.ShownStart) * eased;
                item.ShownEnd = entry.From.ShownEnd + (entry.TargetShownEnd - entry.From.ShownEnd) * eased;
                item.VisualBefore = entry.From.Before + (entry.TargetPad - entry.From.Before) * eased;
                item.VisualAfter = entry.From.After + (entry.TargetPad - entry.From.After) * eased;
                item.VisualTrimStart = entry.From.TrimStart + (item.TrimStart - entry.From.TrimStart) * eased;
                item.VisualTrimEnd = entry.From.TrimEnd + (item.TrimEnd - entry.From.TrimEnd) * eased;
            }
            UpdateTrimVisuals();
            if (t >= 1)
            {
                StopStripAnimation();
                QueueVisibleThumbnails();
            }
        };
        CompositionTarget.Rendering += _stripAnimation;
    }

    private void StopStripAnimation()
    {
        if (_stripAnimation == null) return;
        CompositionTarget.Rendering -= _stripAnimation;
        _stripAnimation = null;
    }

    private void UpdateClipSelection()
    {
        RemoveVideoButton.IsEnabled = _selectedClip != null && _clips.Count > 0;
        UpdateFrameStepButtons();
    }

    private void TrimSelected(bool start, double seconds)
    {
        var clip = _selectedClip!;
        double gap = Math.Min(.05, clip.Duration);
        if (start) SaveSelectedTrim(clip, Math.Clamp(seconds, 0, clip.TrimEnd - gap), clip.TrimEnd);
        else SaveSelectedTrim(clip, clip.TrimStart, Math.Clamp(seconds, clip.TrimStart + gap, clip.Duration));
    }

    private void SaveSelectedTrim(TimelineClip clip, double start, double end)
    {
        var previous = ClipAt(_editedPlayhead);
        double sourceTime = previous.SourceTime(_editedPlayhead);
        clip.TrimStart = start;
        clip.TrimEnd = end;
        clip.VisualTrimStart = start;
        clip.VisualTrimEnd = end;
        RecalculateClipStarts();
        ClearLastSteppedFrame();
        SeekPreview(previous.EditedTime(sourceTime));
        UpdateTrimVisuals();
        UpdateFrameStepButtons();
    }

    private void UpdateSelectedTrimVisuals(TimelineClip clip, double width)
    {
        LayoutClipStrips(width);
        UpdateFilmstripClip();
        double left = clip.StripLeft;
        double shown = clip.ShownEnd - clip.ShownStart;
        double right = clip.StripRight;
        TrimMaskCanvas.Clip = new RectangleGeometry(new Rect(left, 0, clip.StripWidth, FilmstripWell.Height),
            ClipCornerRadius, ClipCornerRadius);
        double start = left + Math.Clamp(clip.VisualTrimStart - clip.ShownStart, 0, shown) * SourceStripScale(clip);
        double end = left + Math.Clamp(clip.VisualTrimEnd - clip.ShownStart, 0, shown) * SourceStripScale(clip);
        Canvas.SetLeft(TrimStartHandle, start - HandleWidth);
        Canvas.SetLeft(TrimEndHandle, end - ClipCornerRadius);
        Canvas.SetLeft(TrimMaskLeft, left);
        TrimMaskLeft.Width = Math.Max(0, start - left);
        Canvas.SetLeft(TrimMaskRight, end);
        TrimMaskRight.Width = Math.Max(0, right - end);
        Canvas.SetLeft(TrimSelectionOutline, start);
        TrimSelectionOutline.Width = Math.Max(0, end - start);
        UpdateTrimColors(clip.TrimStart > 0 || clip.TrimEnd < clip.Duration);
        PlayheadSlider.Margin = new Thickness(_clips[0].StripLeft - PlayheadThumbHalf, 18,
            width - _clips[^1].StripRight - PlayheadThumbHalf, 0);
        ClampPlayheadToTrimBounds();
        UpdatePlayheadOverlayLine();
        UpdateTrimTimestamp();
    }

    private void OnRemoveVideoClick(object sender, RoutedEventArgs e)
    {
        if (_selectedClip is not { } removed) return;
        CancelCandidate();
        CancelStripScrub();
        PushUndoSnapshot(CaptureSnapshot());
        if (_playbackItem == removed) ReleaseCurrentPlayer();
        int index = _clips.IndexOf(removed);
        double position = _editedPlayhead - Math.Clamp(_editedPlayhead - removed.Start, 0, removed.Retained);
        _clips.RemoveAt(index);
        _selectedClip = _clips.Count == 0 ? null : _clips[Math.Min(index, _clips.Count - 1)];
        _editedPlayhead = position;
        RebuildTimeline();
        if (_clips.Count == 0)
        {
            SetPreviewPlaying(false);
            SetTrimRange(0, 1);
            SetTimelineZoom(MinZoom);
            ApplyStaticPreviewState(true);
        }
        else
            SeekPreview(position);
        SetPreviewStatus("");
    }

    private void SeekStripPointer(MouseEventArgs e)
    {
        double x = e.GetPosition(FilmstripWell).X;
        SeekStripPosition(StripAt(x), x);
    }

    private void BeginStripScrub(MouseButtonEventArgs e)
    {
        double x = e.GetPosition(FilmstripWell).X;
        var clip = StripAt(x);
        PlayheadSlider.Focus();
        _stripScrub = TimelineHost.CaptureMouse();
        _stripPress = e.GetPosition(this);
        _stripMoved = false;
        StartPlayheadDrag();
        SeekStripPosition(clip, x);
        SelectClip(clip);
        if (!_stripScrub)
        {
            EndPlayheadDrag();
            ShowTimestampBriefly();
        }
        e.Handled = true;
    }

    private void OnStripMouseMove(object sender, MouseEventArgs e)
    {
        if (!_stripScrub) return;
        _stripMoved |= (e.GetPosition(this) - _stripPress).Length >= 1;
        if (_stripMoved) SeekStripPointer(e);
        e.Handled = true;
    }

    private void OnStripMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_stripScrub) return;
        if (_stripMoved) SeekStripPointer(e);
        CancelStripScrub();
        if (!_stripMoved) ShowTimestampBriefly();
        e.Handled = true;
    }

    private void OnStripLostCapture(object sender, MouseEventArgs e)
    {
        if (_stripScrub && !TimelineHost.IsMouseCaptured) CancelStripScrub();
    }

    private void CancelStripScrub()
    {
        if (!_stripScrub) return;
        _stripScrub = false;
        TimelineHost.ReleaseMouseCapture();
        EndPlayheadDrag();
    }
}
