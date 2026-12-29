using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using REViceEditor.Controls;

namespace REViceEditor;

public partial class MainWindow
{
    private const int CachedClipLimit = 16;
    private const double ClipGap = 10;
    private const double ClipCornerRadius = 8;
    private readonly SemaphoreSlim _thumbnailReaderGate = new(1);
    private readonly LinkedList<TimelineClip> _thumbnailCache = new();

    private void RebuildThumbnailStrips()
    {
        ClipThumbnails.Children.Clear();
        ClipThumbnails.ColumnDefinitions.Clear();
        ClipThumbnails.SetResourceReference(Panel.BackgroundProperty, "Brush.FloatingPanel");
        double sourceDuration = _clips.Sum(clip => clip.Duration);
        foreach (var clip in _clips)
        {
            int target = clip.Compatibility == null ? VideoThumbnailReader.SlotCount : 12;
            int count = Math.Clamp((int)Math.Round(target * clip.Duration / sourceDuration), 1, target);
            clip.Slots = Enumerable.Range(0, count).Select(i => (int)((i + .5) * VideoThumbnailReader.SlotCount / count)).ToArray();
            var images = new UniformGrid { Rows = 1, Columns = count };
            clip.TileBrushes = clip.Slots.Select(slot => new ImageBrush(clip.Frames[slot])
            {
                Stretch = Stretch.UniformToFill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            }).ToArray();
            clip.TileViews = clip.TileBrushes.Select(brush => new Border { Background = brush }).ToArray();
            foreach (var view in clip.TileViews) images.Children.Add(view);
            var strip = new Grid();
            var canvas = new Canvas { ClipToBounds = true };
            images.Height = FilmstripWell.Height;
            canvas.Children.Add(images);
            strip.Children.Add(canvas);
            clip.Filmstrip = images;
            clip.Strip = strip;
            strip.SizeChanged += (_, _) => CropStrip(clip);
            strip.SetResourceReference(Panel.BackgroundProperty, "Brush.SliderTrackBg");
            strip.SizeChanged += (_, e) => strip.Clip = new RectangleGeometry(
                new Rect(e.NewSize), ClipCornerRadius, ClipCornerRadius);
            Grid.SetColumn(strip, ClipThumbnails.Children.Count);
            ClipThumbnails.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(clip.Duration, GridUnitType.Star) });
            ClipThumbnails.Children.Add(strip);
        }
    }

    private void QueueVisibleThumbnails()
    {
        if (_clips.Count == 0 || !VideoToolPanel.IsVisible) return;
        if (_filmstripScale <= 0) return;
        double left = TimelineScrollViewer.HorizontalOffset;
        double right = left + TimelineScrollViewer.ViewportWidth;
        var visible = _clips.Where(clip => clip.StripRight > left && clip.StripLeft <= right).ToArray();
        int stripBudget = CachedClipLimit - 1;
        int stripCount = Math.Min(visible.Length, stripBudget);
        for (int i = 0; i < stripCount; i++)
        {
            int index = visible.Length <= stripBudget ? i : (int)((long)i * (visible.Length - 1) / (stripBudget - 1));
            var clip = visible[index];
            if (clip.Slots.Length == 0) continue;
            double scale = SourceStripScale(clip);
            double tile = clip.Duration * scale / clip.Slots.Length;
            double sourceLeft = clip.StripLeft - clip.ShownStart * scale;
            int[] visibleSlots = clip.Slots.Where((_, index) =>
                sourceLeft + (index + 1) * tile > Math.Max(left, clip.StripLeft) &&
                sourceLeft + index * tile <= Math.Min(right, clip.StripRight)).ToArray();
            if (visibleSlots.Length > 0)
                RequestThumbnails(clip, visibleSlots);
        }
    }

    private void RequestThumbnails(TimelineClip clip, int[] slots)
    {
        _thumbnailCache.Remove(clip);
        _thumbnailCache.AddLast(clip);
        if (_thumbnailCache.Count > CachedClipLimit)
            ClearThumbnails(_thumbnailCache.First!.Value);
        if (clip.ThumbnailJob != null) return;
        int[] missing = slots.Where(clip.Attempted.Add).ToArray();
        if (missing.Length == 0) return;
        var job = new CancellationTokenSource();
        clip.ThumbnailJob = job;
        _ = LoadClipThumbnailsAsync(clip, missing, job);
    }

    private void ClearThumbnails(TimelineClip clip)
    {
        _thumbnailCache.Remove(clip);
        clip.ThumbnailJob?.Cancel();
        clip.ThumbnailJob = null;
        clip.Attempted.Clear();
        Array.Clear(clip.Frames);
        foreach (var brush in clip.TileBrushes) brush.ImageSource = null;
    }

    private async Task LoadClipThumbnailsAsync(TimelineClip clip, int[] slots, CancellationTokenSource job)
    {
        CancellationToken token = job.Token;
        var duration = TimeSpan.FromSeconds(clip.Duration);
        string path = clip.Compatibility is { VideoConverted: true } copy
            ? copy.PlaybackUri.LocalPath : clip.OriginalSource.LocalPath;
        try
        {
            await _thumbnailReaderGate.WaitAsync(token);
            try
            {
                job.CancelAfter(TimeSpan.FromSeconds(30));
                await Task.Run(() => VideoThumbnailReader.Read(path, duration, slots, (slot, image) =>
                {
                    _ = Dispatcher.InvokeAsync(() =>
                    {
                        if (token.IsCancellationRequested) return;
                        clip.Frames[slot] = image;
                        int index = Array.IndexOf(clip.Slots, slot);
                        if (index >= 0 && index < clip.TileBrushes.Length)
                            clip.TileBrushes[index].ImageSource = image;
                    }, DispatcherPriority.Background, token);
                }, token), token);
            }
            finally { _thumbnailReaderGate.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is COMException or InvalidDataException or DllNotFoundException
            or EntryPointNotFoundException or InvalidCastException or OverflowException)
        {
            Trace.TraceWarning("Timeline thumbnail generation stopped: {0}", error.Message);
        }
        finally
        {
            if (clip.ThumbnailJob == job)
            {
                clip.ThumbnailJob = null;
                if (_clips.Contains(clip)) QueueVisibleThumbnails();
            }
            job.Dispose();
        }
    }

    private void DisposeTimelineClip(TimelineClip clip)
    {
        _previewOwners.Remove(clip);
        ClearThumbnails(clip);
        CancelFrameTimesProbe(clip);
        clip.Compatibility?.Dispose();
        clip.StereoPreview?.Dispose();
        clip.MonoPreview?.Dispose();
        clip.Compatibility = null;
        clip.StereoPreview = null;
        clip.MonoPreview = null;
        DisposeSpeedPreview(clip);
    }
}
