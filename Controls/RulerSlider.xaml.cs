using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace REViceEditor.Controls;

/// <summary>
/// Centered scrolling ruler-style slider shared by Adjust and Filters intensity.
/// - Yellow marker stays fixed at the horizontal center.
/// - No persistent tick numbers; a single whole-number value appears above the
///   marker ONLY while dragging and hides immediately on release or cancel.
/// - Moves smoothly (including between ticks) while dragging, then animates to
///   snap the nearest tick to the center marker on mouse release.
/// - Supports click-to-snap and 1-tick keyboard stepping.
/// </summary>
public partial class RulerSlider : UserControl
{
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(RulerSlider),
        new PropertyMetadata(-10.0, OnScalePropertyChanged));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(RulerSlider),
        new PropertyMetadata(10.0, OnScalePropertyChanged));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RulerSlider),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValuePropertyChanged, CoerceValueToRange));

    public static readonly DependencyProperty TickStepProperty = DependencyProperty.Register(
        nameof(TickStep), typeof(double), typeof(RulerSlider),
        new PropertyMetadata(1.0, OnScalePropertyChanged));

    public static readonly DependencyProperty MajorEveryTicksProperty = DependencyProperty.Register(
        nameof(MajorEveryTicks), typeof(int), typeof(RulerSlider),
        new PropertyMetadata(5, OnScalePropertyChanged));

    public static readonly DependencyProperty TickSpacingProperty = DependencyProperty.Register(
        nameof(TickSpacing), typeof(double), typeof(RulerSlider),
        new PropertyMetadata(24.0, OnScalePropertyChanged));

    public static readonly DependencyProperty AccessibleLabelProperty = DependencyProperty.Register(
        nameof(AccessibleLabel), typeof(string), typeof(RulerSlider),
        new PropertyMetadata("Value ruler slider", OnAccessibleLabelChanged));

    public static readonly DependencyProperty DefaultValueProperty = DependencyProperty.Register(
        nameof(DefaultValue), typeof(double), typeof(RulerSlider),
        new PropertyMetadata(0.0, OnDefaultValuePropertyChanged));

    public static readonly DependencyProperty ValueSuffixProperty = DependencyProperty.Register(
        nameof(ValueSuffix), typeof(string), typeof(RulerSlider),
        new PropertyMetadata(""));

    /// <summary>Optional custom readout formatter (e.g. "1.0x" for speed ruler). Null uses default integer readout.</summary>
    public Func<double, string>? ValueFormatter { get; set; }

    /// <summary>Optional predicate deciding which ticks use the prominent major gray color.</summary>
    public Func<double, bool>? IsMajorTickPredicate { get; set; }

    /// <summary>Whether to display the built-in drag-only numeric readout above the center marker.</summary>
    public bool ShowDragReadout { get; set; } = true;

    public event RoutedPropertyChangedEventHandler<double>? ValueChanged;
    public event Action? DragStarted;
    public event Action<double?>? DragPreviewChanged;

    internal double DragThreshold { get; set; } = 2.5;

    private bool _isDragging;
    private bool _didMoveDuringDrag;
    private double _dragStartX;
    private double _dragStartValue;
    private double _liveValue;

    // Per-tick crossing animation (each tick shrinks independently with fixed duration & easing, 0% idle CPU)
    private sealed class TickVisual
    {
        public required Rectangle BaseTick { get; init; }
        public required Rectangle BrightOverlay { get; init; }
        public required ScaleTransform Scale { get; init; }
        public required double BaseHeight { get; init; }
        public required double X { get; init; }
        public double Emphasis;
        public bool IsShrinking;
        public double ShrinkFrom;
        public double ShrinkElapsed;
    }
    private readonly List<TickVisual> _tickVisuals = new();
    private bool _isWaveLoopAttached;
    private const double TickBaselineY = 52.0;    // Exact bottom of CenterMarker (Height=28, Margin.Bottom=2 inside Height=54)
    private const double MarkerHeight = 28.0;
    private const double MaxWaveTickHeight = 28.0;
    private const double RestingTickHeight = 12.0; // Uniform resting height for every tick (including every 10th)
    private const double RestingTickWidth = 1.5;   // Uniform stroke thickness for every tick
    private const double SettleDurationSeconds = 0.28; // Fixed settling duration independent of drag speed
    private int _activeTickIndex = -1;
    private double _lastCrossingCoord;
    private bool _hasLastCrossingCoord;
    private long _lastWaveTimestamp;

    public int ActiveTickIndex => _activeTickIndex;
    public double CurrentWaveIntensity => _activeTickIndex >= 0 && _activeTickIndex < _tickVisuals.Count
        ? _tickVisuals[_activeTickIndex].Emphasis
        : (_tickVisuals.Count > 0 ? _tickVisuals.Max(tv => tv.Emphasis) : 0.0);
    public double CurrentWaveDirection => 0.0;

    /// <summary>Current nearest whole-number drag readout visibility (for test/UI verification).</summary>
    public bool IsDragReadoutVisible => DragValueText.Visibility == Visibility.Visible;

    /// <summary>Current displayed drag readout string.</summary>
    public string DragReadoutText => DragValueText.Text;

    /// <summary>Current raw continuous track offset X.</summary>
    public double CurrentTrackOffsetX => TrackTranslate.X;

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double TickStep
    {
        get => (double)GetValue(TickStepProperty);
        set => SetValue(TickStepProperty, value);
    }

    public int MajorEveryTicks
    {
        get => (int)GetValue(MajorEveryTicksProperty);
        set => SetValue(MajorEveryTicksProperty, value);
    }

    public double TickSpacing
    {
        get => (double)GetValue(TickSpacingProperty);
        set => SetValue(TickSpacingProperty, value);
    }

    public string AccessibleLabel
    {
        get => (string)GetValue(AccessibleLabelProperty);
        set => SetValue(AccessibleLabelProperty, value);
    }

    /// <summary>Reset/default value tick marked with a small gray dot above the ruler strip.</summary>
    public double DefaultValue
    {
        get => (double)GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

    private Ellipse? _defaultValueDot;
    public bool IsDefaultValueDotVisible => _defaultValueDot?.Visibility == Visibility.Visible;

    public string ValueSuffix
    {
        get => (string)GetValue(ValueSuffixProperty);
        set => SetValue(ValueSuffixProperty, value);
    }

    public RulerSlider()
    {
        InitializeComponent();
        Loaded += (_, _) => { RebuildScale(); PositionTrackForValue(Value, animate: false); };
        Unloaded += (_, _) => StopWaveLoop();
        SizeChanged += (_, _) => { if (!_isDragging) PositionTrackForValue(Value, animate: false); };
        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
        LostMouseCapture += (_, _) => CancelDrag();
        KeyDown += OnKeyDown;
    }

    private static void OnScalePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RulerSlider ruler)
        {
            if (e.Property == MinimumProperty || e.Property == MaximumProperty) ruler.CoerceValue(ValueProperty);
            ruler.RebuildScale();
            ruler.PositionTrackForValue(ruler.Value, animate: false);
        }
    }

    private static object CoerceValueToRange(DependencyObject d, object value)
    {
        var ruler = (RulerSlider)d;
        double requested = (double)value;
        return Math.Clamp(double.IsFinite(requested) ? requested : 0, ruler.Minimum, Math.Max(ruler.Minimum, ruler.Maximum));
    }

    private static void OnValuePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RulerSlider ruler)
        {
            if (!ruler._isDragging)
            {
                ruler.PositionTrackForValue((double)e.NewValue, animate: false);
            }
            ruler.UpdateDefaultValueDotVisibility(ruler._isDragging ? ruler._liveValue : (double)e.NewValue);
            ruler.ValueChanged?.Invoke(ruler, new RoutedPropertyChangedEventArgs<double>((double)e.OldValue, (double)e.NewValue));
        }
    }

    private static void OnDefaultValuePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RulerSlider ruler)
            ruler.UpdateDefaultValueDot();
    }

    private static void OnAccessibleLabelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RulerSlider ruler && e.NewValue is string label)
        {
            AutomationProperties.SetName(ruler, label);
        }
    }

    public double SnapValue(double raw)
    {
        double step = Math.Max(0.0001, TickStep);
        double clamped = Math.Clamp(raw, Minimum, Maximum);
        double stepsFromMin = Math.Round((clamped - Minimum) / step);
        return Math.Clamp(Minimum + (stepsFromMin * step), Minimum, Maximum);
    }

    /// <summary>Moves the tick currently at localX under the center marker with smooth snap.</summary>
    public void ClickAtX(double localX, bool animate = true)
    {
        double centerX = ActualWidth / 2.0;
        double deltaPx = localX - centerX;
        double deltaTicks = deltaPx / Math.Max(1.0, TickSpacing);
        double next = SnapValue(Value + (deltaTicks * TickStep));
        SetCurrentValue(ValueProperty, next);
        PositionTrackForValue(next, animate);
    }

    /// <summary>Simulates a smooth in-progress drag position (between ticks) and shows the nearest tick readout.</summary>
    public void SetSmoothDragValue(double continuousValue)
    {
        BeginDrag();
        _liveValue = Math.Clamp(continuousValue, Minimum, Maximum);
        PositionTrackForValue(_liveValue, animate: false);
        UpdateDragReadout(_liveValue);
        UpdateDefaultValueDotVisibility(_liveValue);
        DragValueText.Visibility = ShowDragReadout ? Visibility.Visible : Visibility.Collapsed;
        DragPreviewChanged?.Invoke(_liveValue);
    }

    /// <summary>Ends a drag, snaps to the nearest tick, hides the readout, and commits Value.</summary>
    public void EndDragAndSnap(bool animate = true)
    {
        if (!_isDragging) return;
        _isDragging = false;
        DragValueText.Visibility = Visibility.Collapsed;
        ReleaseActiveTickForSettle();

        double snapped = SnapValue(_liveValue);
        SetCurrentValue(ValueProperty, snapped);
        PositionTrackForValue(snapped, animate);
        DragPreviewChanged?.Invoke(null);
    }

    public void CancelDrag()
    {
        if (!_isDragging) return;
        _isDragging = false;
        DragValueText.Visibility = Visibility.Collapsed;
        ReleaseActiveTickForSettle();
        PositionTrackForValue(Value, animate: true);
        ReleaseMouseCapture();
        DragPreviewChanged?.Invoke(null);
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        Point p = e.GetPosition(this);
        _dragStartX = p.X;
        _dragStartValue = Value;
        _liveValue = Value;
        _didMoveDuringDrag = false;

        TrackTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        UpdateDragReadout(_liveValue);
        DragValueText.Visibility = ShowDragReadout ? Visibility.Visible : Visibility.Collapsed;

        if (CaptureMouse()) BeginDrag();
        else DragValueText.Visibility = Visibility.Collapsed;
        e.Handled = true;
    }

    private void BeginDrag()
    {
        if (_isDragging) return;
        _isDragging = true;
        _hasLastCrossingCoord = true;
        _lastCrossingCoord = GetCurrentTickCoord(TrackTranslate.X);
        DragStarted?.Invoke();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;
        double currentX = e.GetPosition(this).X;
        double deltaPx = currentX - _dragStartX;
        if (Math.Abs(deltaPx) > DragThreshold) _didMoveDuringDrag = true;

        // Smooth continuous movement (including between ticks!)
        double deltaTicks = -deltaPx / Math.Max(1.0, TickSpacing);
        double previous = _liveValue;
        _liveValue = Math.Clamp(_dragStartValue + (deltaTicks * TickStep), Minimum, Maximum);
        PositionTrackForValue(_liveValue, animate: false);
        UpdateDragReadout(_liveValue);
        UpdateDefaultValueDotVisibility(_liveValue);
        if (_liveValue != previous) DragPreviewChanged?.Invoke(_liveValue);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        Point p = e.GetPosition(this);
        bool wasClick = !_didMoveDuringDrag;
        double finalLive = _liveValue;

        // Clear dragging flag BEFORE ReleaseMouseCapture so LostMouseCapture does not cancel/revert!
        _isDragging = false;
        DragValueText.Visibility = Visibility.Collapsed;
        ReleaseActiveTickForSettle();
        ReleaseMouseCapture();

        if (wasClick)
        {
            ClickAtX(p.X, animate: true);
        }
        else
        {
            double snapped = SnapValue(finalLive);
            SetCurrentValue(ValueProperty, snapped);
            PositionTrackForValue(snapped, animate: true);
        }
        DragPreviewChanged?.Invoke(null);
        e.Handled = true;
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (_isDragging)
        {
            if (e.Key == Key.Escape)
            {
                CancelDrag();
                e.Handled = true;
            }
            return;
        }

        double step = Math.Max(0.0001, TickStep);
        switch (e.Key)
        {
            case Key.Left:
            case Key.Down:
                SetCurrentValue(ValueProperty, SnapValue(Value - step));
                PositionTrackForValue(Value, animate: true);
                e.Handled = true;
                break;
            case Key.Right:
            case Key.Up:
                SetCurrentValue(ValueProperty, SnapValue(Value + step));
                PositionTrackForValue(Value, animate: true);
                e.Handled = true;
                break;
            case Key.Home:
                SetCurrentValue(ValueProperty, Minimum);
                PositionTrackForValue(Value, animate: true);
                e.Handled = true;
                break;
            case Key.End:
                SetCurrentValue(ValueProperty, Maximum);
                PositionTrackForValue(Value, animate: true);
                e.Handled = true;
                break;
        }
    }

    private void UpdateDragReadout(double continuousValue)
    {
        double nearest = SnapValue(continuousValue);
        if (ValueFormatter != null)
        {
            DragValueText.Text = ValueFormatter(nearest);
            return;
        }
        double rounded = Math.Round(nearest);
        if (Math.Abs(rounded) < 0.0001) rounded = 0;
        string sign = rounded > 0 && ValueSuffix == "°" ? "+" : "";
        DragValueText.Text = $"{sign}{rounded:0}{ValueSuffix}";
    }

    private void RebuildScale()
    {
        RulerTrackCanvas.Children.Clear();
        _tickVisuals.Clear();
        double step = Math.Max(0.0001, TickStep);
        double range = Maximum - Minimum;
        if (range <= 0) return;

        int tickCount = (int)Math.Round(range / step) + 1;
        int majorEvery = Math.Max(1, MajorEveryTicks);
        double spacing = Math.Max(8.0, TickSpacing);

        for (int i = 0; i < tickCount; i++)
        {
            double val = Minimum + (i * step);
            double x = i * spacing;
            // Tie prominent-tick spacing to ruler values (every tenth tick, including 0), or optional predicate.
            bool isMajor = IsMajorTickPredicate != null
                ? IsMajorTickPredicate(val)
                : (Math.Abs((int)Math.Round(val)) % majorEvery == 0);

            double tickWidth = RestingTickWidth;
            double tickHeight = RestingTickHeight;
            var scale = new ScaleTransform(1.0, 1.0);

            var tick = new Rectangle
            {
                Width = tickWidth,
                Height = tickHeight,
                RadiusX = 0.65,
                RadiusY = 0.65,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 1.0),
                RenderTransform = scale
            };
            tick.SetResourceReference(
                Shape.FillProperty,
                isMajor ? "Brush.RulerTickMajor" : "Brush.RulerTickMinor");

            var overlay = new Rectangle
            {
                Width = tickWidth,
                Height = tickHeight,
                RadiusX = 0.65,
                RadiusY = 0.65,
                Opacity = 0.0,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 1.0),
                RenderTransform = scale
            };
            overlay.SetResourceReference(Shape.FillProperty, "Brush.TextPrimary");

            double left = x - (tickWidth / 2.0);
            double top = TickBaselineY - tickHeight;
            Canvas.SetLeft(tick, left);
            Canvas.SetTop(tick, top);
            Canvas.SetLeft(overlay, left);
            Canvas.SetTop(overlay, top);

            RulerTrackCanvas.Children.Add(tick);
            RulerTrackCanvas.Children.Add(overlay);
            _tickVisuals.Add(new TickVisual
            {
                BaseTick = tick,
                BrightOverlay = overlay,
                Scale = scale,
                BaseHeight = tickHeight,
                X = x
            });
        }

        _activeTickIndex = -1;
        _hasLastCrossingCoord = false;

        // Small gray dot anchored directly above the configured default-value tick
        _defaultValueDot = new Ellipse
        {
            Width = 4.5,
            Height = 4.5,
            IsHitTestVisible = false
        };
        _defaultValueDot.SetResourceReference(Shape.FillProperty, "Brush.RulerTickMajor");
        RulerTrackCanvas.Children.Add(_defaultValueDot);
        UpdateDefaultValueDot();
    }

    private void UpdateDefaultValueDot()
    {
        if (_defaultValueDot == null) return;
        double step = Math.Max(0.0001, TickStep);
        double spacing = Math.Max(8.0, TickSpacing);
        if (DefaultValue < Minimum - 0.001 || DefaultValue > Maximum + 0.001)
        {
            _defaultValueDot.Visibility = Visibility.Collapsed;
            return;
        }
        double defaultIndex = (DefaultValue - Minimum) / step;
        Canvas.SetLeft(_defaultValueDot, (defaultIndex * spacing) - (_defaultValueDot.Width / 2.0));
        // Close to the resting tick (top at TickBaselineY - RestingTickHeight = 40.0) with a small 2.5px gap
        Canvas.SetTop(_defaultValueDot, 33.0);
        Panel.SetZIndex(_defaultValueDot, 1);
        UpdateDefaultValueDotVisibility(_isDragging ? _liveValue : Value);
    }

    private void UpdateDefaultValueDotVisibility(double currentValue)
    {
        if (_defaultValueDot == null) return;
        bool inRange = DefaultValue >= Minimum - 0.001 && DefaultValue <= Maximum + 0.001;
        bool atDefault = Math.Abs(currentValue - DefaultValue) < Math.Max(0.05, TickStep * 0.15);
        _defaultValueDot.Visibility = (inRange && !atDefault) ? Visibility.Visible : Visibility.Collapsed;
    }

    private double GetCurrentTickCoord(double trackX)
    {
        double width = ViewportGrid.ActualWidth;
        double spacing = Math.Max(8.0, TickSpacing);
        return ((width / 2.0) - trackX) / spacing;
    }

    private void CrossTick(int index)
    {
        if (index < 0 || index >= _tickVisuals.Count) return;
        if (_activeTickIndex == index) return;

        // Start shrinking the previous active tick from its current emphasis.
        if (_activeTickIndex >= 0 && _activeTickIndex < _tickVisuals.Count)
        {
            var prev = _tickVisuals[_activeTickIndex];
            if (prev.Emphasis > 0.001)
            {
                prev.IsShrinking = true;
                prev.ShrinkFrom = prev.Emphasis;
                prev.ShrinkElapsed = 0.0;
            }
        }

        // Raise the newly crossed tick to full marker height & bright foreground immediately.
        var tv = _tickVisuals[index];
        tv.Emphasis = 1.0;
        tv.IsShrinking = false;
        tv.ShrinkFrom = 1.0;
        tv.ShrinkElapsed = 0.0;
        ApplyTickVisual(tv);

        _activeTickIndex = index;
        EnsureWaveLoop();
    }

    private void ReleaseActiveTickForSettle()
    {
        if (_activeTickIndex >= 0 && _activeTickIndex < _tickVisuals.Count)
        {
            var tv = _tickVisuals[_activeTickIndex];
            if (tv.Emphasis > 0.001)
            {
                tv.IsShrinking = true;
                tv.ShrinkFrom = tv.Emphasis;
                tv.ShrinkElapsed = 0.0;
                EnsureWaveLoop();
            }
        }
        _activeTickIndex = -1;
    }

    private static void ApplyTickVisual(TickVisual tv)
    {
        double emphasis = Math.Clamp(tv.Emphasis, 0.0, 1.0);
        double targetHeight = tv.BaseHeight + ((MaxWaveTickHeight - tv.BaseHeight) * emphasis);
        tv.Scale.ScaleY = targetHeight / tv.BaseHeight;
        tv.BrightOverlay.Opacity = emphasis;
    }

    private void ProcessCrossings(double newTrackX)
    {
        if (!_isDragging || _tickVisuals.Count == 0 || ViewportGrid.ActualWidth <= 0) return;

        double newCoord = GetCurrentTickCoord(newTrackX);
        if (!_hasLastCrossingCoord)
        {
            _lastCrossingCoord = newCoord;
            _hasLastCrossingCoord = true;
            return;
        }

        // Process EVERY integer tick crossed between _lastCrossingCoord and newCoord,
        // even if a single pointer event jumped across multiple ticks.
        if (newCoord > _lastCrossingCoord)
        {
            int first = (int)Math.Floor(_lastCrossingCoord) + 1;
            int last = (int)Math.Floor(newCoord);
            for (int idx = first; idx <= last; idx++)
                CrossTick(idx);
        }
        else if (newCoord < _lastCrossingCoord)
        {
            int first = (int)Math.Ceiling(_lastCrossingCoord) - 1;
            int last = (int)Math.Ceiling(newCoord);
            for (int idx = first; idx >= last; idx--)
                CrossTick(idx);
        }

        _lastCrossingCoord = newCoord;
    }

    private void EnsureWaveLoop()
    {
        if (_isWaveLoopAttached) return;
        _isWaveLoopAttached = true;
        _lastWaveTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += OnWaveRendering;
    }

    private void StopWaveLoop()
    {
        if (!_isWaveLoopAttached) return;
        _isWaveLoopAttached = false;
        CompositionTarget.Rendering -= OnWaveRendering;
    }

    private void OnWaveRendering(object? sender, EventArgs e)
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double dt = Math.Clamp((double)(now - _lastWaveTimestamp) / System.Diagnostics.Stopwatch.Frequency, 0.001, 0.05);
        _lastWaveTimestamp = now;

        // Also check crossings in case TrackTranslate.X is animating on click/release.
        if (_isDragging)
            ProcessCrossings(TrackTranslate.X);

        bool anyShrinking = false;
        foreach (var tv in _tickVisuals)
        {
            if (!tv.IsShrinking) continue;
            tv.ShrinkElapsed += dt;
            double progress = Math.Clamp(tv.ShrinkElapsed / SettleDurationSeconds, 0.0, 1.0);
            double eased = 1.0 - Math.Pow(1.0 - progress, 3.0);
            tv.Emphasis = tv.ShrinkFrom * (1.0 - eased);
            if (progress >= 1.0)
            {
                tv.Emphasis = 0.0;
                tv.IsShrinking = false;
            }
            else
            {
                anyShrinking = true;
            }
            ApplyTickVisual(tv);
        }

        if (!anyShrinking && _activeTickIndex < 0 && !_isDragging)
            StopWaveLoop();
    }

    /// <summary>Returns (ScaleY, Brightness) for ticks within ±maxTicks of the center marker (verification hook).</summary>
    public List<(double SignedTick, double ScaleY, double Brightness)> GetTickWaveStates(double maxTicks = 7.0)
    {
        var result = new List<(double, double, double)>();
        double width = ViewportGrid.ActualWidth;
        if (width <= 0) return result;
        double centerX = width / 2.0;
        double spacing = Math.Max(8.0, TickSpacing);
        double currentTrackX = TrackTranslate.X;
        foreach (var tv in _tickVisuals)
        {
            double signedTicks = (tv.X + currentTrackX - centerX) / spacing;
            if (Math.Abs(signedTicks) <= maxTicks)
                result.Add((signedTicks, tv.Scale.ScaleY, tv.BrightOverlay.Opacity));
        }
        return result;
    }

    private void PositionTrackForValue(double value, bool animate)
    {
        double width = ViewportGrid.ActualWidth;
        if (width <= 0) return;

        double step = Math.Max(0.0001, TickStep);
        double tickIndex = (value - Minimum) / step;
        double valueX = tickIndex * Math.Max(8.0, TickSpacing);
        double targetX = (width / 2.0) - valueX;

        if (!animate)
        {
            TrackTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            TrackTranslate.X = targetX;
            ProcessCrossings(targetX);
            return;
        }

        TrackTranslate.BeginAnimation(
            TranslateTransform.XProperty,
            new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }
}
