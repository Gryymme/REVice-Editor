using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using REViceEditor.Controls;

namespace REViceEditor;

public partial class MainWindow
{
    private sealed class TimelineClip(Uri originalSource)
    {
        public Uri OriginalSource { get; } = originalSource;
        public double Duration { get; set; }
        public double TrimStart { get; set; }
        public double TrimEnd { get; set; }
        public double Retained => TrimEnd - TrimStart;
        public double Start { get; set; }
        public double End => Start + Retained;
        public double ShownStart { get; set; }
        public double ShownEnd { get; set; }
        public double StripLeft { get; set; }
        public double StripWidth { get; set; }
        public double StripRight => StripLeft + StripWidth;
        public CompatiblePreview? Compatibility { get; set; }
        public BitmapSource?[] Frames { get; } = new BitmapSource?[VideoThumbnailReader.SlotCount];
        public HashSet<int> Attempted { get; } = [];
        public CancellationTokenSource? ThumbnailJob { get; set; }
        public int[] Slots { get; set; } = [];
        public Image[] Images { get; set; } = [];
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

    private TimelineClip StripAt(double x)
    {
        for (int i = 0; i < _clips.Count - 1; i++)
            if (x < (_clips[i].StripRight + _clips[i + 1].StripLeft) / 2) return _clips[i];
        return _clips[^1];
    }

    private double ToDisplayTime(double seconds)
    {
        var clip = ClipAt(seconds);
        double local = Math.Clamp(seconds - clip.Start, 0, clip.Retained) + clip.TrimStart;
        double first = _clips[0].StripLeft;
        double x = clip.StripLeft + Math.Clamp(local - clip.ShownStart, 0, clip.ShownEnd - clip.ShownStart) * _filmstripScale;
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
        double local = clip.ShownStart + (x - clip.StripLeft) / _filmstripScale;
        SeekPreview(clip.Start + Math.Clamp(local - clip.TrimStart, 0, clip.Retained));
    }

    private void RebuildTimeline()
    {
        _trimDragHandle?.CancelDrag();
        StopStripAnimation();
        _selectedClip ??= _clips.FirstOrDefault();
        RecalculateClipStarts();
        foreach (var clip in _clips)
        {
            clip.ShownStart = clip == _selectedClip ? 0 : clip.TrimStart;
            clip.ShownEnd = clip == _selectedClip ? clip.Duration : clip.TrimEnd;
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
        DisplayDuration = _clips.Sum(clip => clip.ShownEnd - clip.ShownStart);
        _filmstripScale = (room - seams * gap) / DisplayDuration;
        double x = 0;
        for (int i = 0; i < _clips.Count; i++)
        {
            var item = _clips[i];
            double before = item == _selectedClip ? HandleWidth : 0;
            double after = (item == _selectedClip ? HandleWidth : 0) + (i < seams ? gap : 0);
            item.StripLeft = x + before;
            item.StripWidth = (item.ShownEnd - item.ShownStart) * _filmstripScale;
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
        StopStripAnimation();
        _selectedClip = clip;
        UpdateClipSelection();
        UpdateTrimVisuals();
        var starts = _clips.Select(item => (item, item.ShownStart, item.ShownEnd)).ToArray();
        var clock = Stopwatch.StartNew();
        _stripAnimation = (_, _) =>
        {
            double t = Math.Clamp(clock.Elapsed.TotalMilliseconds / 160, 0, 1);
            double eased = 1 - Math.Pow(1 - t, 3);
            foreach (var (item, start, end) in starts)
            {
                item.ShownStart = start + ((item == clip ? 0 : item.TrimStart) - start) * eased;
                item.ShownEnd = end + ((item == clip ? item.Duration : item.TrimEnd) - end) * eased;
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

    private void UpdateClipSelection() => RemoveVideoButton.IsEnabled = _selectedClip != null;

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
        double sourceTime = previous.TrimStart + _editedPlayhead - previous.Start;
        clip.TrimStart = start;
        clip.TrimEnd = end;
        RecalculateClipStarts();
        SeekPreview(previous.Start + Math.Clamp(sourceTime - previous.TrimStart, 0, previous.Retained));
        UpdateTrimVisuals();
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
        double start = left + Math.Clamp(clip.TrimStart - clip.ShownStart, 0, shown) * _filmstripScale;
        double end = left + Math.Clamp(clip.TrimEnd - clip.ShownStart, 0, shown) * _filmstripScale;
        Canvas.SetLeft(TrimStartHandle, start - HandleWidth);
        Canvas.SetLeft(TrimEndHandle, end);
        Canvas.SetLeft(TrimMaskLeft, left);
        TrimMaskLeft.Width = start - left;
        Canvas.SetLeft(TrimMaskRight, end);
        TrimMaskRight.Width = right - end;
        Canvas.SetLeft(TrimSelectionOutline, start);
        TrimSelectionOutline.Width = end - start;
        UpdateTrimColors(clip.TrimStart > 0 || clip.TrimEnd < clip.Duration);
        PlayheadSlider.Margin = new Thickness(_clips[0].StripLeft - PlayheadThumbHalf, 18,
            width - _clips[^1].StripRight - PlayheadThumbHalf, 0);
        ClampPlayheadToTrimBounds();
        UpdateTrimTimestamp();
    }

    private void OnRemoveVideoClick(object sender, RoutedEventArgs e)
    {
        if (_selectedClip is not { } removed) return;
        CancelCandidate();
        CancelStripScrub();
        if (_playbackItem == removed) ReleaseCurrentPlayer();
        int index = _clips.IndexOf(removed);
        double position = _editedPlayhead - Math.Clamp(_editedPlayhead - removed.Start, 0, removed.Retained);
        _clips.RemoveAt(index);
        DisposeTimelineClip(removed);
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
