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

    public static readonly DependencyProperty ValueSuffixProperty = DependencyProperty.Register(
        nameof(ValueSuffix), typeof(string), typeof(RulerSlider),
        new PropertyMetadata(""));

    public event RoutedPropertyChangedEventHandler<double>? ValueChanged;
    public event Action? DragStarted;
    public event Action<double?>? DragPreviewChanged;

    internal double DragThreshold { get; set; } = 2.5;

    private bool _isDragging;
    private bool _didMoveDuringDrag;
    private double _dragStartX;
    private double _dragStartValue;
    private double _liveValue;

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

    public string ValueSuffix
    {
        get => (string)GetValue(ValueSuffixProperty);
        set => SetValue(ValueSuffixProperty, value);
    }

    public RulerSlider()
    {
        InitializeComponent();
        Loaded += (_, _) => { RebuildScale(); PositionTrackForValue(Value, animate: false); };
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
            ruler.ValueChanged?.Invoke(ruler, new RoutedPropertyChangedEventArgs<double>((double)e.OldValue, (double)e.NewValue));
        }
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
        DragValueText.Visibility = Visibility.Visible;
        DragPreviewChanged?.Invoke(_liveValue);
    }

    /// <summary>Ends a drag, snaps to the nearest tick, hides the readout, and commits Value.</summary>
    public void EndDragAndSnap(bool animate = true)
    {
        if (!_isDragging) return;
        _isDragging = false;
        DragValueText.Visibility = Visibility.Collapsed;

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
        DragValueText.Visibility = Visibility.Visible;

        if (CaptureMouse()) BeginDrag();
        else DragValueText.Visibility = Visibility.Collapsed;
        e.Handled = true;
    }

    private void BeginDrag()
    {
        if (_isDragging) return;
        _isDragging = true;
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
        double rounded = Math.Round(nearest);
        if (Math.Abs(rounded) < 0.0001) rounded = 0;
        string sign = rounded > 0 && ValueSuffix == "°" ? "+" : "";
        DragValueText.Text = $"{sign}{rounded:0}{ValueSuffix}";
    }

    private void RebuildScale()
    {
        RulerTrackCanvas.Children.Clear();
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
            bool isMajor = (i % majorEvery == 0) || Math.Abs(val) < 0.0001;

            double tickHeight = isMajor ? 16.0 : 12.0;
            var tick = new Rectangle
            {
                Width = isMajor ? 1.8 : 1.3,
                Height = tickHeight,
                RadiusX = 0.65,
                RadiusY = 0.65,
                IsHitTestVisible = false
            };
            tick.SetResourceReference(
                Shape.FillProperty,
                isMajor ? "Brush.RulerTickMajor" : "Brush.RulerTickMinor");

            Canvas.SetLeft(tick, x - (tick.Width / 2.0));
            Canvas.SetTop(tick, 50.0 - 6.0 - tickHeight);
            RulerTrackCanvas.Children.Add(tick);
        }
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
