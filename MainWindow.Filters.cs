using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using REViceEditor.Controls;
using REViceEditor.Export;

namespace REViceEditor;

public partial class MainWindow
{
    private readonly List<Image> _filterTileImages = [];
    private sealed record FilterTileRequest(object Source, double Seconds, string Adjustments, CropState Crop);
    private CancellationTokenSource? _filterTileJob;
    private FilterTileRequest? _wantedFilterTiles;
    private FilterTileRequest? _completedFilterTiles;
    private (object Source, double Seconds, string Adjustments)? _filterTilePosition;
    private bool _showingFilterSampleTiles;
    private FilterPreviewEffect? _filterPreviewEffect;
    private (string Name, double Strength) _displayFilter;

    private static readonly DependencyPropertyKey IsFilterThumbnailsLoadingPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(IsFilterThumbnailsLoading), typeof(bool), typeof(MainWindow),
            new PropertyMetadata(false));

    public static readonly DependencyProperty IsFilterThumbnailsLoadingProperty =
        IsFilterThumbnailsLoadingPropertyKey.DependencyProperty;

    public bool IsFilterThumbnailsLoading => (bool)GetValue(IsFilterThumbnailsLoadingProperty);

    private void SetFilterThumbnailsLoading(bool value) => SetValue(IsFilterThumbnailsLoadingPropertyKey, value);

    private double CommittedFilterIntensity => FilterIntensities.GetValueOrDefault(SelectedFilter, 100);

    private void UpdateFilterPreviewEffect()
    {
        double intensity = _filterIntensityDrag && _liveVideoRulerValue is { } live ? live : CommittedFilterIntensity;
        double strength = FilterLooks.Strength(intensity);
        if (!HasPreviewMedia || strength == 0 || FilterLooks.Find(SelectedFilter) is not { } look)
        {
            if (PreviewFilterHost.Effect != null) PreviewFilterHost.Effect = null;
            return;
        }

        _filterPreviewEffect ??= new FilterPreviewEffect();
        if (_displayFilter != (SelectedFilter, strength))
        {
            _filterPreviewEffect.SetLook(look, strength);
            _displayFilter = (SelectedFilter, strength);
        }
        if (PreviewFilterHost.Effect == null) PreviewFilterHost.Effect = _filterPreviewEffect;
    }

    private void BuildFilterThumbnails()
    {
        foreach (string name in FilterLooks.Names)
        {
            var image = new Image { Stretch = Stretch.UniformToFill };
            image.SizeChanged += (_, e) => image.Clip = new RectangleGeometry(new Rect(e.NewSize), 6, 6);
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            _filterTileImages.Add(image);
            bool original = name == FilterLooks.Original;
            var button = new RadioButton
            {
                GroupName = "FilterPreset",
                Style = (Style)FindResource("RadioButton.FilterSquare"),
                Margin = new Thickness(original ? 0 : 10, 0, 0, 0),
                Tag = name,
                ToolTip = name,
                IsChecked = original,
                Content = image
            };
            AutomationProperties.SetName(button, name);
            button.Checked += OnFilterChecked;
            button.Click += (_, _) =>
            {
                if (_isPlaying && button.IsChecked == true) SetPreviewPlaying(false, capturePosition: true);
            };
            FilterThumbnailsRow.Children.Add(button);
        }
        ResetProjectFilters();
    }

    private void SetFilterSampleTiles(bool showSample)
    {
        if (showSample == _showingFilterSampleTiles) return;
        _showingFilterSampleTiles = showSample;
        for (int i = 0; i < _filterTileImages.Count; i++)
        {
            string asset = FilterLooks.Names[i].ToLowerInvariant().Replace(' ', '-');
            _filterTileImages[i].Source = showSample
                ? new BitmapImage(new Uri($"pack://application:,,,/REViceEditor;component/Assets/Samples/filter-{asset}.png"))
                : null;
        }
    }

    private void ResetProjectFilters()
    {
        FilterIntensitySlider.CancelDrag();
        InvalidateFilterTiles(clearImages: true);
        FilterIntensities.Clear();
        foreach (string name in FilterLooks.Names) FilterIntensities[name] = 100;
        SelectedFilter = FilterLooks.Original;
        SyncFilterControls();
    }

    private void SyncFilterControls(bool animate = false)
    {
        SelectedFilterLabel.Text = SelectedFilter;
        foreach (var button in FilterThumbnailsRow.Children.OfType<RadioButton>())
            button.IsChecked = Equals(button.Tag, SelectedFilter);

        bool hasLook = SelectedFilter != FilterLooks.Original;
        bool suppressed = _suppressSliderCallback;
        _suppressSliderCallback = true;
        try { FilterIntensitySlider.Value = CommittedFilterIntensity; }
        finally { _suppressSliderCallback = suppressed; }
        FilterIntensitySlider.IsEnabled = hasLook;
        FilterIntensitySlider.IsHitTestVisible = hasLook;
        double opacity = hasLook ? 1 : 0;
        if (animate)
            FilterIntensitySlider.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(150)));
        else
        {
            FilterIntensitySlider.BeginAnimation(OpacityProperty, null);
            FilterIntensitySlider.Opacity = opacity;
        }
    }

    private void OnFilterChecked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string name } || name == SelectedFilter || _restoringHistory) return;
        FilterIntensitySlider.CancelDrag();
        if (_isLoaded) RecordCurrentStateForUndo();
        SelectedFilter = name;
        SyncFilterControls(animate: true);
        if (_isPlaying) SetPreviewPlaying(false, capturePosition: true);
        else RefreshAdjustedPreview();
    }

    private void OnFilterIntensityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSliderCallback || _restoringHistory || SelectedFilter == FilterLooks.Original ||
            Math.Abs(e.NewValue - CommittedFilterIntensity) <= .001) return;
        RecordCurrentStateForUndo();
        FilterIntensities[SelectedFilter] = e.NewValue;
        if (_isPlaying) SetPreviewPlaying(false, capturePosition: true);
        else if (!_adjustDragActive) RefreshAdjustedPreview();
    }

    private void OnFiltersPanelVisibilityChanged()
    {
        if (_activeVisiblePanelIndex != 3)
        {
            FilterIntensitySlider.CancelDrag();
            InvalidateFilterTiles();
        }
        RefreshAdjustedPreview();
    }

    private void InvalidateFilterTiles(bool clearImages = false)
    {
        _filterTileJob?.Cancel();
        _wantedFilterTiles = null;
        _completedFilterTiles = null;
        ClearPublishedFilterTiles(clearImages);
    }

    private void ClearPublishedFilterTiles(bool clearImages = false)
    {
        if (_filterTilePosition == null && !clearImages) return;
        _filterTilePosition = null;
        if (clearImages && !_showingFilterSampleTiles)
            foreach (Image image in _filterTileImages) image.Source = null;
    }

    private void RefreshFilterTiles()
    {
        if (_isPlaying)
        {
            InvalidateFilterTiles();
            SetFilterThumbnailsLoading(_activeClip != null || _loadingClip != null);
            return;
        }
        if (_activeVisiblePanelIndex != 3 || !HasPreviewMedia || CropSource is not { } source)
        {
            SetFilterThumbnailsLoading(_activeVisiblePanelIndex == 3 && _loadingClip != null);
            return;
        }

        string adjustments = AdjustmentFilters.Build(AdjustValues);
        double seconds = _photo == null && _playbackItem is { } clip ? AdjustedSourceTime(clip) : 0;
        var position = new FilterTileRequest(source, seconds, adjustments, CurrentCrop);
        if (_wantedFilterTiles != position)
        {
            InvalidateFilterTiles();
            _wantedFilterTiles = position;
        }
        var request = _wantedFilterTiles!;
        if (ReferenceEquals(_completedFilterTiles, request)) return;

        SetFilterThumbnailsLoading(true);
        if (_filterTileJob != null) return;
        if (adjustments.Length > 0 && (_photo != null
            ? ExportTools.FfmpegAvailable && _shownPhotoGrade != adjustments
            : _displayedAdjustment is not { Playing: false } displayed || displayed.Clip != source ||
              displayed.Seconds != request.Seconds || displayed.Filter != adjustments)) return;

        var job = new CancellationTokenSource();
        _filterTileJob = job;
        _ = RenderFilterTilesAsync(request, job);
    }

    private BitmapSource? CaptureFilterTileFrame()
    {
        // Render the visible video surface below the live look. A square VisualBrush captures
        // the actual decoder image without moving the playhead or reopening the source.
        var source = PreviewMediaHost;
        if (!HasPreviewMedia || source.ActualWidth < 1 || source.ActualHeight < 1) return null;
        Rect bounds = CropOutputBounds(CurrentCrop);
        double side = Math.Min(bounds.Width, bounds.Height);
        int size = ExportTools.FilterTileSize;
        var brush = new VisualBrush(source)
        {
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(bounds.X + (bounds.Width - side) / 2, bounds.Y + (bounds.Height - side) / 2, side, side),
            Stretch = Stretch.Fill
        };
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
            drawing.DrawRectangle(brush, null, new Rect(0, 0, size, size));
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private async Task RenderFilterTilesAsync(FilterTileRequest request, CancellationTokenSource job)
    {
        BitmapSource[]? tiles = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(job.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            // Let the paused decoder surface settle after a seek and coalesce requests during scrubbing.
            await Task.Delay(180, timeout.Token).ConfigureAwait(false);
            BitmapSource? source = await Dispatcher.InvokeAsync(() =>
                ReferenceEquals(_wantedFilterTiles, request) && !_isPlaying ? CaptureFilterTileFrame() : null,
                DispatcherPriority.ContextIdle, timeout.Token);
            if (source != null)
            {
                tiles = await Task.Run(async () =>
                {
                    using var frame = new MemoryStream();
                    var encoder = new BmpBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(source));
                    encoder.Save(frame);
                    byte[] bytes = await ExportTools.RenderCapturedFilterTilesAsync(frame.ToArray(), timeout.Token).ConfigureAwait(false);
                    BitmapSource strip = DecodePreviewBitmap(bytes);
                    int size = ExportTools.FilterTileSize;
                    if (strip.PixelWidth != size * FilterLooks.Names.Count || strip.PixelHeight != size)
                        throw new InvalidDataException("Unexpected filter thumbnail dimensions.");
                    return FilterLooks.Names.Select((_, index) =>
                    {
                        if (index == 0) return source;
                        var tile = new CroppedBitmap(strip, new Int32Rect(index * size, 0, size, size));
                        tile.Freeze();
                        return (BitmapSource)tile;
                    }).ToArray();
                }, timeout.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or InvalidDataException or FormatException or NotSupportedException or
            InvalidOperationException or UnauthorizedAccessException or Win32Exception)
        {
            Trace.TraceWarning("Could not render filter thumbnails: {0}", error.Message);
        }
        try
        {
            await Dispatcher.InvokeAsync(() =>
            {
                _filterTileJob = null;
                if (!job.IsCancellationRequested && !_isPlaying && _activeVisiblePanelIndex == 3 &&
                    ReferenceEquals(_wantedFilterTiles, request))
                {
                    _completedFilterTiles = request;
                    if (tiles != null)
                    {
                        _filterTilePosition = (request.Source, request.Seconds, request.Adjustments);
                        for (int i = 0; i < tiles.Length; i++) _filterTileImages[i].Source = tiles[i];
                    }
                    SetFilterThumbnailsLoading(false);
                }
                RefreshFilterTiles();
            });
        }
        catch (OperationCanceledException) when (Dispatcher.HasShutdownStarted) { }
        finally { job.Dispose(); }
    }
}
