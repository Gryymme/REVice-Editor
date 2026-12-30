using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using REViceEditor.Controls;
using REViceEditor.Export;

namespace REViceEditor;

public enum CropToolGroup
{
    Transform,
    AspectRatio
}

public sealed record CropCustomValues(string Unit, string Width, string Height);

public partial class MainWindow
{
    private static readonly (string Name, double Min, double Max, int MajorEvery)[] CropTransformDefs =
    [
        ("STRAIGHTEN", -45, 45, 15),
        ("VERTICAL", -30, 30, 10),
        ("HORIZONTAL", -30, 30, 10)
    ];

    private static readonly (string Name, double W, double H, string Kind, double? Ratio)[] CropDefs =
    [
        ("FREE", 20, 15, "Free", null),
        ("ORIGINAL", 20, 14, "Original", null),
        ("SQUARE", 15, 15, "Rect", 1.0),
        ("FLAT", 21, 11.5, "Rect", 1.85),
        ("SCOPE", 22, 11, "Scope", 2.39),
        ("9:16", 11, 20, "RatioText", 9.0 / 16.0),
        ("16:9", 20, 11.5, "RatioText", 16.0 / 9.0),
        ("4:5", 13.5, 17, "RatioText", 4.0 / 5.0),
        ("5:4", 18, 14.5, "RatioText", 5.0 / 4.0),
        ("3:4", 13, 17.5, "RatioText", 3.0 / 4.0),
        ("4:3", 18.5, 14, "RatioText", 4.0 / 3.0),
        ("2:3", 12, 17.5, "RatioText", 2.0 / 3.0),
        ("3:2", 19.5, 13, "RatioText", 3.0 / 2.0),
        ("5:7", 12.5, 17.5, "RatioText", 5.0 / 7.0),
        ("7:5", 18.5, 13.2, "RatioText", 7.0 / 5.0),
        ("1:2", 10, 19, "RatioText", 1.0 / 2.0),
        ("2:1", 21, 10.5, "RatioText", 2.0 / 1.0),
        ("CUSTOM", 18, 15, "Custom", null)
    ];

    public static readonly string[] CustomCropUnits = ["Ratio", "Pixels", "Inches", "Centimeters"];

    // -------------------------------------------------------------------
    // Public state & event hooks for Codex media integration
    // -------------------------------------------------------------------
    public CropToolGroup ActiveCropGroup { get; private set; } = CropToolGroup.Transform;
    public string SelectedCropTransform { get; private set; } = "";
    private object? CropSource => (object?)_photo ?? _playbackItem;
    private CropState CurrentCrop => _photo != null ? _photoCrop : _playbackItem?.Crop ?? CropState.Default;
    public string SelectedCropPreset => CurrentCrop.Preset;
    public Dictionary<string, double> CropTransformValues => new(StringComparer.Ordinal)
    {
        ["STRAIGHTEN"] = CurrentCrop.Straighten,
        ["VERTICAL"] = CurrentCrop.Vertical,
        ["HORIZONTAL"] = CurrentCrop.Horizontal
    };
    public double StraightenAngle => CurrentCrop.Straighten;
    public double VerticalAngle => CurrentCrop.Vertical;
    public double HorizontalAngle => CurrentCrop.Horizontal;

    /// <summary>Normalized crop rectangle in [0..1, 0..1] preview-frame coordinates.</summary>
    public Rect CropRectNormalized
    {
        get
        {
            var rect = _liveCropRegion ?? CurrentCrop.DisplayRegion;
            return new Rect(rect.X, rect.Y, rect.Width, rect.Height);
        }
    }

    /// <summary>Custom values saved from the "Use Custom Values" modal.</summary>
    public string CustomCropUnit => CurrentCrop.Unit;
    public string CustomCropWidthText => CurrentCrop.SwapsAxes ? CurrentCrop.CustomHeight : CurrentCrop.CustomWidth;
    public string CustomCropHeightText => CurrentCrop.SwapsAxes ? CurrentCrop.CustomWidth : CurrentCrop.CustomHeight;
    public bool IsCustomCropModalOpen => CustomCropModalOverlay.Visibility == Visibility.Visible;

    public event Action<string, double>? CropTransformValueChanged;
    public event Action<string>? CropPresetSelected;
    public event Action<Rect>? CropRectChanged;
    public event Action<CropCustomValues>? CustomCropValuesSaved;
    public event Action? CustomCropValuesCanceled;

    /// <summary>Command and event hooks for the Crop tab Reset, Mirror Video, and Rotate actions.</summary>
    public ICommand? ResetCropCommand { get; set; }
    public event EventHandler? CropResetRequested;
    public ICommand? MirrorVideoCommand { get; set; }
    public event EventHandler? MirrorVideoRequested;
    public ICommand? RotateVideoCommand { get; set; }
    public event EventHandler? RotateVideoRequested;

    private bool _isClosingCustomCropModal;
    private bool _isHoveringGroupSwitch;
    private string? _hoveredGroupSwitchLabel;
    private bool _suppressCropRulerCallback;
    private bool _syncingCropControls;
    private object? _cropUiSource;
    private object? _customCropSource;
    private Thumb? _cropDragThumb;
    private bool _cropRulerDragging;
    private bool _showCropPlaybackFrame;
    private CropPreviewEffect? _cropPreviewEffect;
    private (CropState Crop, Size Surface, double Aspect)? _displayCrop;
    private double? _liveCropAngle;
    private CropRegion? _liveCropRegion;
    private CropRegion _cropDragStartRect;
    private Point _cropDragStartPoint;
    private string? _activeCropDragHandle;

    // -------------------------------------------------------------------
    // Build Crop UI rows
    // -------------------------------------------------------------------
    private void BuildCropUI()
    {
        BuildCropTransformButtons();
        BuildCropPresets();
        CropRulerSlider.DragThreshold = 0;
        CropRulerSlider.DragStarted += BeginCropRulerDrag;
        CropRulerSlider.DragPreviewChanged += PreviewCropRulerDrag;
        CustomCropUnitsCombo.SelectionChanged += (_, _) => ValidateCustomCropInputs();
        foreach (TextBox box in new[] { CustomCropWidthTextBox, CustomCropHeightTextBox })
        {
            box.TextChanged += (_, _) => ValidateCustomCropInputs();
            box.PreviewTextInput += (_, e) => e.Handled = !AcceptCustomCropText(box, e.Text);
            DataObject.AddPastingHandler(box, (_, e) =>
            {
                if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text || !AcceptCustomCropText(box, text))
                    e.CancelCommand();
            });
        }
        ApplyCropGroupVisuals(animate: false);
        UpdateCropLabelDisplay();
        UpdatePreviewCropOverlayVisibility();
    }

    private void BuildCropTransformButtons()
    {
        CropTransformButtonsRow.Children.Clear();
        for (int i = 0; i < CropTransformDefs.Length; i++)
        {
            var (name, _, _, _) = CropTransformDefs[i];
            var btn = new RadioButton
            {
                GroupName = "CropTransformTool",
                Style = (Style)FindResource("RadioButton.AdjustCircle"),
                Margin = new Thickness(i == 0 ? 0 : 12, 0, 0, 0),
                Tag = name,
                ToolTip = ToTitleCase(name),
                IsChecked = false,
                Content = CreateCropTransformIcon(name)
            };
            AutomationProperties.SetName(btn, ToTitleCase(name));
            btn.Checked += OnCropTransformChecked;
            CropTransformButtonsRow.Children.Add(btn);
        }

        // Separate mirror and rotate (90° CCW) actions before the divider.
        CropTransformButtonsRow.Children.Add(CreateCropActionButton(
            name: "CropMirrorVideoButton",
            label: "Mirror",
            hoverLabel: "MIRROR",
            icon: CreateMirrorIcon(),
            margin: new Thickness(12, 0, 0, 0),
            onClick: () =>
            {
                if (MirrorVideoCommand?.CanExecute(null) == true)
                    MirrorVideoCommand.Execute(null);
                MirrorVideoRequested?.Invoke(this, EventArgs.Empty);
            }));

        CropTransformButtonsRow.Children.Add(CreateCropActionButton(
            name: "CropRotateVideoButton",
            label: "Rotate",
            hoverLabel: "ROTATE",
            icon: CreateRotateQuarterTurnIcon(),
            margin: new Thickness(12, 0, 0, 0),
            onClick: () =>
            {
                if (RotateVideoCommand?.CanExecute(null) == true)
                    RotateVideoCommand.Execute(null);
                RotateVideoRequested?.Invoke(this, EventArgs.Empty);
            }));

        CropTransformButtonsRow.Children.Add(CreateCropGroupDivider(leftMargin: 12, rightMargin: 12));

        var switchBtn = CreateCropGroupSwitchButton(
            actionLabel: "Crop",
            icon: CreateCropOnlyIcon(),
            margin: new Thickness(0),
            onClick: (_, _) => SetCropToolGroup(CropToolGroup.AspectRatio, animate: true));
        CropTransformButtonsRow.Children.Add(switchBtn);

        CropTransformButtonsRow.Children.Add(CreateCropResetButton(margin: new Thickness(10, 0, 0, 0)));
    }

    private void BuildCropPresets()
    {
        CropPresetsRow.Children.Clear();
        for (int i = 0; i < CropDefs.Length; i++)
        {
            var (name, w, h, kind, _) = CropDefs[i];
            bool isRatio = kind == "RatioText";
            string accessibleName = isRatio ? $"Aspect ratio {name}" : $"Crop {ToTitleCase(name)}";
            string tooltip = isRatio ? name : ToTitleCase(name);

            var btn = new RadioButton
            {
                GroupName = "CropPreset",
                Style = (Style)FindResource("RadioButton.AdjustCircle"),
                Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0),
                Tag = name,
                ToolTip = tooltip,
                IsChecked = string.Equals(name, SelectedCropPreset, StringComparison.Ordinal),
                Content = CreateCropPresetContent(name, w, h, kind)
            };
            AutomationProperties.SetName(btn, accessibleName);
            btn.Checked += OnCropPresetChecked;
            btn.Click += (_, _) => ResumeCropCanvas();
            if (string.Equals(name, "CUSTOM", StringComparison.Ordinal))
            {
                // Allow re-clicking CUSTOM to reopen the modal.
                btn.Click += OnCustomCropPresetClick;
            }
            if (name == "ORIGINAL") btn.Click += (_, _) => ApplyCropPreset("ORIGINAL");
            CropPresetsRow.Children.Add(btn);
        }

        // Decorative vertical divider + Rotate group-switch button immediately to the right of CUSTOM.
        CropPresetsRow.Children.Add(CreateCropGroupDivider(leftMargin: 10, rightMargin: 10));

        var rotateSwitchBtn = CreateCropGroupSwitchButton(
            actionLabel: "Rotate",
            icon: CreateRotateOnlyIcon(),
            margin: new Thickness(0),
            onClick: (_, _) => SetCropToolGroup(CropToolGroup.Transform, animate: true));
        CropPresetsRow.Children.Add(rotateSwitchBtn);

        CropPresetsRow.Children.Add(CreateCropResetButton(margin: new Thickness(10, 0, 0, 0)));
    }

    private Button CreateCropActionButton(string name, string label, string hoverLabel, UIElement icon, Thickness margin, Action onClick)
    {
        var btn = new Button
        {
            Name = name,
            Style = (Style)FindResource("Button.AdjustCircleAction"),
            Margin = margin,
            ToolTip = label,
            Tag = label,
            Content = icon
        };
        AutomationProperties.SetName(btn, label);
        btn.Click += (_, _) => onClick();
        btn.MouseEnter += (_, _) =>
        {
            _isHoveringGroupSwitch = true;
            _hoveredGroupSwitchLabel = hoverLabel;
            UpdateCropLabelDisplay();
        };
        btn.MouseLeave += (_, _) =>
        {
            _isHoveringGroupSwitch = false;
            _hoveredGroupSwitchLabel = null;
            UpdateCropLabelDisplay();
        };
        btn.GotKeyboardFocus += (_, _) =>
        {
            _isHoveringGroupSwitch = true;
            _hoveredGroupSwitchLabel = hoverLabel;
            UpdateCropLabelDisplay();
        };
        btn.LostKeyboardFocus += (_, _) =>
        {
            _isHoveringGroupSwitch = false;
            _hoveredGroupSwitchLabel = null;
            UpdateCropLabelDisplay();
        };
        return btn;
    }

    private static UIElement CreateMirrorIcon()
    {
        var canvas = new Canvas { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var fgBinding = new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
        };
        var axis = new Line { X1 = 10, Y1 = 2.5, X2 = 10, Y2 = 17.5, StrokeThickness = 1.4, StrokeDashArray = new DoubleCollection { 2, 1.8 } };
        axis.SetBinding(Shape.StrokeProperty, fgBinding);
        var leftTri = new Polygon
        {
            Points = new PointCollection { new(8, 5), new(2.5, 15), new(8, 15) },
            StrokeThickness = 1.4,
            StrokeLineJoin = PenLineJoin.Round
        };
        leftTri.SetBinding(Shape.StrokeProperty, fgBinding);
        leftTri.SetBinding(Shape.FillProperty, fgBinding);
        var rightTri = new Polygon
        {
            Points = new PointCollection { new(12, 5), new(17.5, 15), new(12, 15) },
            StrokeThickness = 1.4,
            StrokeLineJoin = PenLineJoin.Round
        };
        rightTri.SetBinding(Shape.StrokeProperty, fgBinding);
        canvas.Children.Add(axis);
        canvas.Children.Add(leftTri);
        canvas.Children.Add(rightTri);
        return canvas;
    }

    private static UIElement CreateRotateQuarterTurnIcon()
    {
        var path = new Path
        {
            Width = 20,
            Height = 20,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Data = Geometry.Parse(
                "M 7.5,9.5 L 15.5,9.5 Q 17,9.5 17,11 L 17,16 Q 17,17.5 15.5,17.5 L 7.5,17.5 Q 6,17.5 6,16 L 6,11 Q 6,9.5 7.5,9.5 Z " +
                "M 11.5,6.5 A 5.2,5.2 0 0 0 5.5,3.2 L 7.8,1.2 M 5.5,3.2 L 7.8,5.4")
        };
        path.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
        });
        return path;
    }

    internal static UIElement CreateResetIcon()
    {
        // Clean circular counter-clockwise reset arrow with single-barb arrowhead
        var path = new Path
        {
            Width = 20,
            Height = 20,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Data = Geometry.Parse("M 4.4,7.4 A 7.4,7.4 0 1 1 3.2,12.2 M 4.4,3.2 L 4.4,7.6 L 8.6,7.6")
        };
        path.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
        });
        return path;
    }

    private Button CreateCropResetButton(Thickness margin)
    {
        var btn = new Button
        {
            Style = (Style)FindResource("Button.AdjustCircleAction"),
            Margin = margin,
            ToolTip = "Reset",
            Tag = "Reset",
            Content = CreateResetIcon()
        };
        AutomationProperties.SetName(btn, "Reset crop");
        btn.Click += (_, _) =>
        {
            if (ResetCropCommand?.CanExecute(null) == true)
                ResetCropCommand.Execute(null);
            CropResetRequested?.Invoke(this, EventArgs.Empty);
        };
        btn.MouseEnter += (_, _) =>
        {
            _isHoveringGroupSwitch = true;
            _hoveredGroupSwitchLabel = "RESET";
            UpdateCropLabelDisplay();
        };
        btn.MouseLeave += (_, _) =>
        {
            _isHoveringGroupSwitch = false;
            _hoveredGroupSwitchLabel = null;
            UpdateCropLabelDisplay();
        };
        btn.GotKeyboardFocus += (_, _) =>
        {
            _isHoveringGroupSwitch = true;
            _hoveredGroupSwitchLabel = "RESET";
            UpdateCropLabelDisplay();
        };
        btn.LostKeyboardFocus += (_, _) =>
        {
            _isHoveringGroupSwitch = false;
            _hoveredGroupSwitchLabel = null;
            UpdateCropLabelDisplay();
        };
        return btn;
    }

    internal static UIElement CreateCropGroupDivider(double leftMargin, double rightMargin)
    {
        var divider = new Border
        {
            Width = 1,
            Height = 26,
            CornerRadius = new CornerRadius(0.5),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(leftMargin, 0, rightMargin, 0),
            IsHitTestVisible = false,
            Focusable = false
        };
        divider.SetResourceReference(Border.BackgroundProperty, "Brush.AdjustCircleBorder");
        return divider;
    }

    private Button CreateCropGroupSwitchButton(string actionLabel, UIElement icon, Thickness margin, RoutedEventHandler onClick)
    {
        var btn = new Button
        {
            Style = (Style)FindResource("Button.AdjustCircleAction"),
            Margin = margin,
            ToolTip = actionLabel,
            Tag = actionLabel,
            Content = icon
        };
        AutomationProperties.SetName(btn, actionLabel);
        btn.Click += onClick;
        btn.MouseEnter += (_, _) =>
        {
            _isHoveringGroupSwitch = true;
            _hoveredGroupSwitchLabel = actionLabel.ToUpperInvariant();
            UpdateCropLabelDisplay();
        };
        btn.MouseLeave += (_, _) =>
        {
            _isHoveringGroupSwitch = false;
            _hoveredGroupSwitchLabel = null;
            UpdateCropLabelDisplay();
        };
        btn.GotKeyboardFocus += (_, _) =>
        {
            _isHoveringGroupSwitch = true;
            _hoveredGroupSwitchLabel = actionLabel.ToUpperInvariant();
            UpdateCropLabelDisplay();
        };
        btn.LostKeyboardFocus += (_, _) =>
        {
            _isHoveringGroupSwitch = false;
            _hoveredGroupSwitchLabel = null;
            UpdateCropLabelDisplay();
        };
        return btn;
    }

    private static UIElement CreateCropTransformIcon(string name)
    {
        var canvas = new Canvas { Width = 22, Height = 22 };
        if (name == "STRAIGHTEN")
        {
            // Tilted horizon / protractor-like straighten icon
            var box = new Rectangle
            {
                Width = 14,
                Height = 10,
                RadiusX = 1.5,
                RadiusY = 1.5,
                StrokeThickness = 1.5,
                RenderTransform = new RotateTransform(-12, 7, 5)
            };
            box.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
            });
            Canvas.SetLeft(box, 4);
            Canvas.SetTop(box, 6);
            canvas.Children.Add(box);

            var tickL = new Line { X1 = 1, Y1 = 11, X2 = 3.5, Y2 = 11, StrokeThickness = 1.4 };
            var tickR = new Line { X1 = 18.5, Y1 = 11, X2 = 21, Y2 = 11, StrokeThickness = 1.4 };
            var fgBinding = new System.Windows.Data.Binding(nameof(Control.Foreground))
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
            };
            tickL.SetBinding(Shape.StrokeProperty, fgBinding);
            tickR.SetBinding(Shape.StrokeProperty, fgBinding);
            canvas.Children.Add(tickL);
            canvas.Children.Add(tickR);
            return canvas;
        }

        if (name == "VERTICAL")
        {
            // Trapezoid representing vertical keystone/perspective tilt
            var poly = new Polygon
            {
                Points = new PointCollection { new(6, 4), new(16, 4), new(19, 18), new(3, 18) },
                StrokeThickness = 1.5,
                StrokeLineJoin = PenLineJoin.Round
            };
            poly.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
            });
            canvas.Children.Add(poly);

            var mid = new Line { X1 = 11, Y1 = 4, X2 = 11, Y2 = 18, StrokeThickness = 1.1, StrokeDashArray = new DoubleCollection { 2, 2 } };
            mid.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
            });
            canvas.Children.Add(mid);
            return canvas;
        }

        // HORIZONTAL keystone/perspective tilt
        var hPoly = new Polygon
        {
            Points = new PointCollection { new(4, 3), new(18, 6), new(18, 16), new(4, 19) },
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round
        };
        hPoly.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
        });
        canvas.Children.Add(hPoly);

        var hMid = new Line { X1 = 4, Y1 = 11, X2 = 18, Y2 = 11, StrokeThickness = 1.1, StrokeDashArray = new DoubleCollection { 2, 2 } };
        hMid.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
        });
        canvas.Children.Add(hMid);
        return canvas;
    }

    private static UIElement CreateCropOnlyIcon()
    {
        // Standalone crop icon with softly rounded corners and stroke ends
        var path = new Path
        {
            Width = 20,
            Height = 20,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Data = Geometry.Parse(
                "M 6,2 L 6,12 Q 6,14 8,14 L 18,14 " +
                "M 2,6 L 12,6 Q 14,6 14,8 L 14,18")
        };
        path.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
        });
        return path;
    }

    private static UIElement CreateRotateOnlyIcon()
    {
        // Two curved arrows circling clockwise, each with a minimalist single-barb arrowhead
        var path = new Path
        {
            Width = 20,
            Height = 20,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Data = Geometry.Parse(
                // Top-right clockwise arc with single-barb arrowhead
                "M 6.0,3.8 A 7.8,7.8 0 0 1 17.6,9.2 L 15.1,6.9 " +
                // Bottom-left clockwise arc with single-barb arrowhead
                "M 14.0,16.2 A 7.8,7.8 0 0 1 2.4,10.8 L 4.9,13.1")
        };
        path.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1)
        });
        return path;
    }

    private static UIElement CreateCropPresetContent(string name, double w, double h, string kind)
    {
        if (kind == "RatioText")
        {
            return new TextBlock
            {
                Text = name,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        var fgBinding = new System.Windows.Data.Binding(nameof(Control.Foreground))
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
        };

        if (kind == "Free")
        {
            var r = new Rectangle
            {
                Width = w,
                Height = h,
                RadiusX = 2,
                RadiusY = 2,
                StrokeThickness = 1.6,
                StrokeDashArray = new DoubleCollection { 2.2, 1.8 },
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            r.SetBinding(Shape.StrokeProperty, fgBinding);
            return r;
        }

        if (kind == "Original")
        {
            return new TextBlock
            {
                Text = "\uE91B",
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 15,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        if (kind == "Custom")
        {
            return new TextBlock
            {
                Text = "\uE9E9",
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 15,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        if (kind == "Scope")
        {
            // Rectangle whose top and bottom edges curve inward
            var scope = new Path
            {
                Width = w,
                Height = h,
                Stretch = Stretch.Fill,
                StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Data = Geometry.Parse("M 0,0 Q 11,3.2 22,0 L 22,11 Q 11,7.8 0,11 Z")
            };
            scope.SetBinding(Shape.StrokeProperty, fgBinding);
            return scope;
        }

        var rect = new Rectangle
        {
            Width = w,
            Height = h,
            RadiusX = 1.8,
            RadiusY = 1.8,
            StrokeThickness = 1.6,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        rect.SetBinding(Shape.StrokeProperty, fgBinding);
        return rect;
    }

    private static string ToTitleCase(string upper) => upper switch
    {
        "STRAIGHTEN" => "Straighten",
        "VERTICAL" => "Vertical",
        "HORIZONTAL" => "Horizontal",
        "FREE" => "Free",
        "ORIGINAL" => "Original",
        "SQUARE" => "Square",
        "FLAT" => "Flat",
        "SCOPE" => "Scope",
        "CUSTOM" => "Custom",
        _ => upper
    };

    // -------------------------------------------------------------------
    // Group Switching & Selection
    // -------------------------------------------------------------------
    public void SetCropToolGroup(CropToolGroup group, bool animate)
    {
        if (ActiveCropGroup == group) return;
        CancelCropGestures();
        ActiveCropGroup = group;
        _showCropPlaybackFrame = false;
        if (group == CropToolGroup.AspectRatio && _isPlaying) SetPreviewPlaying(false, capturePosition: true);
        _isHoveringGroupSwitch = false;
        _hoveredGroupSwitchLabel = null;
        ApplyCropGroupVisuals(animate);
        UpdateCropLabelDisplay();
        UpdatePreviewCropOverlayVisibility();
        RefreshAdjustedPreview();
    }

    private void ApplyCropGroupVisuals(bool animate)
    {
        bool isTransform = ActiveCropGroup == CropToolGroup.Transform;
        CropTransformRowHost.Visibility = isTransform ? Visibility.Visible : Visibility.Collapsed;
        CropPresetsScrollViewer.Visibility = isTransform ? Visibility.Collapsed : Visibility.Visible;

        bool showRuler = isTransform && !string.IsNullOrEmpty(SelectedCropTransform);
        CropRulerSlider.IsHitTestVisible = showRuler;
        CropRulerSlider.IsEnabled = showRuler;
        if (showRuler)
            SyncCropRuler();

        if (!animate)
        {
            CropRulerSlider.BeginAnimation(OpacityProperty, null);
            CropRulerSlider.Opacity = showRuler ? 1.0 : 0.0;
            return;
        }

        var target = isTransform ? (UIElement)CropTransformRowHost : CropPresetsScrollViewer;
        target.Opacity = 0.0;
        target.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });

        CropRulerSlider.BeginAnimation(OpacityProperty, new DoubleAnimation(showRuler ? 1.0 : 0.0, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
    }

    private void UpdateCropLabelDisplay()
    {
        if (_isHoveringGroupSwitch && !string.IsNullOrEmpty(_hoveredGroupSwitchLabel))
        {
            SelectedCropLabel.Text = _hoveredGroupSwitchLabel;
            SelectedCropLabel.Opacity = 1.0;
            return;
        }

        if (ActiveCropGroup == CropToolGroup.Transform)
        {
            if (string.IsNullOrEmpty(SelectedCropTransform))
            {
                SelectedCropLabel.Text = "";
                SelectedCropLabel.Opacity = 0.0;
            }
            else
            {
                SelectedCropLabel.Text = SelectedCropTransform;
                SelectedCropLabel.Opacity = 1.0;
            }
            return;
        }

        // AspectRatio group: numbered ratios leave the centered label blank.
        var def = CropDefs.FirstOrDefault(d => string.Equals(d.Name, SelectedCropPreset, StringComparison.Ordinal));
        if (def.Kind == "RatioText")
        {
            SelectedCropLabel.Text = "";
            SelectedCropLabel.Opacity = 0.0;
        }
        else
        {
            SelectedCropLabel.Text = SelectedCropPreset;
            SelectedCropLabel.Opacity = string.IsNullOrEmpty(SelectedCropPreset) ? 0.0 : 1.0;
        }
    }

    private void OnCropTransformChecked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string name) return;
        bool wasHidden = CropRulerSlider.Opacity < 0.05;
        SelectedCropTransform = name;
        SyncCropRuler();
        CropRulerSlider.IsHitTestVisible = true;
        CropRulerSlider.IsEnabled = true;
        UpdateCropLabelDisplay();

        if (wasHidden)
        {
            CropRulerSlider.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
        else
        {
            CropRulerSlider.BeginAnimation(OpacityProperty, null);
            CropRulerSlider.Opacity = 1.0;
        }
    }

    private void SyncCropRuler()
    {
        if (string.IsNullOrEmpty(SelectedCropTransform)) return;
        var def = CropTransformDefs.FirstOrDefault(d => string.Equals(d.Name, SelectedCropTransform, StringComparison.Ordinal));
        if (string.IsNullOrEmpty(def.Name)) return;

        CropRulerSlider.CancelDrag();
        bool prev = _suppressCropRulerCallback;
        _suppressCropRulerCallback = true;
        try
        {
            CropRulerSlider.Minimum = def.Min;
            CropRulerSlider.Maximum = def.Max;
            CropRulerSlider.TickStep = 1;
            CropRulerSlider.MajorEveryTicks = def.MajorEvery;
            CropRulerSlider.Value = CurrentCrop.Angle(def.Name);
        }
        finally
        {
            _suppressCropRulerCallback = prev;
        }
    }

    private void OnCropRulerValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressCropRulerCallback || _restoringHistory || string.IsNullOrEmpty(SelectedCropTransform)) return;
        var def = CropTransformDefs.FirstOrDefault(d => string.Equals(d.Name, SelectedCropTransform, StringComparison.Ordinal));
        if (string.IsNullOrEmpty(def.Name)) return;
        double clamped = Math.Clamp(e.NewValue, def.Min, def.Max);
        if (clamped == CurrentCrop.Angle(SelectedCropTransform)) return;
        CommitCrop(CurrentCrop.WithAngle(SelectedCropTransform, clamped), syncControls: false);
        CropTransformValueChanged?.Invoke(SelectedCropTransform, clamped);
    }

    private void OnCropRulerKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.D0 or Key.NumPad0)) return;
        CropRulerSlider.CancelDrag();
        CropRulerSlider.Value = 0;
        e.Handled = true;
    }

    private bool ShowCropCanvas => _activeVisiblePanelIndex == 4 &&
        ActiveCropGroup == CropToolGroup.AspectRatio && !_isPlaying && !_showCropPlaybackFrame;

    private void ResumeCropCanvas()
    {
        if (_isPlaying || !_showCropPlaybackFrame) return;
        _showCropPlaybackFrame = false;
        UpdatePreviewCropOverlayVisibility();
        UpdateCropPreviewEffect();
    }

    private Rect CropSurfaceBounds() =>
        UniformImageBounds(PreviewMediaHost.ActualWidth, PreviewMediaHost.ActualHeight, SourceCropAspect);

    private Rect CropOutputBounds(CropState crop)
    {
        double aspect = crop.InDisplayAxes(SourceCropAspect) ?? 1;
        var input = UniformImageBounds(PreviewMediaHost.ActualWidth, PreviewMediaHost.ActualHeight, aspect);
        var region = crop.DisplayRegion;
        var output = UniformImageBounds(input.Width, input.Height, aspect * region.Width / region.Height);
        output.Offset(input.X, input.Y);
        return output;
    }

    private void OnCropPreviewSurfaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateCropPreviewEffect();
        PositionCapturedPhotoPreview();
    }

    private void UpdateCropPreviewEffect(bool showRetainedFrame = false)
    {
        var crop = _liveCropAngle is { } angle ? CurrentCrop.WithAngle(SelectedCropTransform, angle) : CurrentCrop;
        var horizontal = crop.SwapsAxes ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        var vertical = crop.SwapsAxes ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        PopulatedPreviewLayer.HorizontalAlignment = horizontal;
        PopulatedPreviewLayer.VerticalAlignment = vertical;
        UpdatePreviewBoxSize();
        if (ShowCropCanvas && !showRetainedFrame) crop = crop with { Region = CropRegion.Full };
        if (!HasPreviewMedia || !crop.IsEdited)
        {
            PreviewMediaHost.Effect = null;
            _displayCrop = null;
            return;
        }

        var surface = PreviewMediaHost.RenderSize;
        if (surface.Width <= 0 || surface.Height <= 0) return;
        double aspect = SourceCropAspect;
        var presentation = (crop, surface, aspect);
        if (_displayCrop == presentation) return;

        Rect Normalize(Rect r) => new(r.X / surface.Width, r.Y / surface.Height,
            r.Width / surface.Width, r.Height / surface.Height);
        _cropPreviewEffect ??= new CropPreviewEffect();
        _cropPreviewEffect.SetGeometry(crop, aspect, Normalize(CropSurfaceBounds()), Normalize(CropOutputBounds(crop)));
        PreviewMediaHost.Effect = _cropPreviewEffect;
        _displayCrop = presentation;
    }

    private void OnCropPanelChanged(bool entering)
    {
        if (entering) SetCropToolGroup(CropToolGroup.Transform, animate: false);
        else
        {
            CancelCropGestures();
            CloseCustomCropModal(animate: false);
        }
        UpdatePreviewCropOverlayVisibility();
    }

    private void SyncCropClip()
    {
        if (_cropUiSource == CropSource) return;
        _cropUiSource = CropSource;
        CancelCropGestures();
        CloseCustomCropModal(animate: false);
        SyncCropControls();
    }

    private void SyncCropControls()
    {
        _syncingCropControls = true;
        try
        {
            foreach (var button in CropPresetsRow.Children.OfType<RadioButton>())
                button.IsChecked = Equals(button.Tag, SelectedCropPreset);
            SyncCropRuler();
            UpdateCropLabelDisplay();
            UpdatePreviewCropOverlayVisibility();
        }
        finally { _syncingCropControls = false; }
    }

    private bool CanEditCrop => HasPreviewMedia && CropSource != null;

    private void ChangeClipOrientation(bool rotate)
    {
        if (_restoringHistory || _photo == null && _selectedClip == null) return;
        CancelCropGestures();
        var selected = _selectedClip;
        var crop = _photo != null ? _photoCrop : selected!.Crop;
        // The mirror is on the displayed horizontal axis. Compose a turn in that same space.
        var edited = rotate
            ? crop with { QuarterTurns = (crop.QuarterTurns + (crop.Mirrored ? 3 : 1)) % 4 }
            : crop with { Mirrored = !crop.Mirrored };
        if (_photo != null || selected == _playbackItem)
            CommitCrop(edited);
        else
        {
            RecordCurrentStateForUndo();
            selected!.Crop = edited;
        }
    }

    private void ResetTimelineCrops()
    {
        if ((!HasTimelineClips && _photo == null) || _restoringHistory) return;
        CancelCropGestures();
        if (_photo != null)
        {
            CommitCrop(CropState.Default);
            return;
        }
        if (_clips.All(clip => clip.Crop == CropState.Default)) return;

        RecordCurrentStateForUndo();
        foreach (var clip in _clips)
            clip.Crop = CropState.Default;
        SyncCropControls();
        RefreshAdjustedPreview();
    }

    private void CommitCrop(CropState crop, bool syncControls = true)
    {
        if (!CanEditCrop || CurrentCrop == crop) return;
        if (_isPlaying) SetPreviewPlaying(false, capturePosition: true);
        RecordCurrentStateForUndo();
        if (_photo != null) _photoCrop = crop;
        else _playbackItem!.Crop = crop;
        if (syncControls) SyncCropControls();
        if (!_cropRulerDragging) RefreshAdjustedPreview();
    }

    private void BeginCropEdit()
    {
        _adjustDragActive = true;
        PlayPauseButton.IsEnabled = false;
        if (_isPlaying) SetPreviewPlaying(false, capturePosition: true);
    }

    private void FinishCropEdit()
    {
        _adjustDragActive = false;
        PlayPauseButton.IsEnabled = HasTimelineClips;
        RefreshAdjustedPreview();
    }

    private void BeginCropRulerDrag()
    {
        if (!CanEditCrop) return;
        _cropRulerDragging = true;
        BeginCropEdit();
    }

    private void PreviewCropRulerDrag(double? value)
    {
        if (!_cropRulerDragging) return;
        _liveCropAngle = value;
        if (value.HasValue) UpdateCropPreviewEffect();
        else
        {
            _cropRulerDragging = false;
            FinishCropEdit();
        }
    }

    private void CancelCropGestures()
    {
        _cropDragThumb?.CancelDrag();
        CropRulerSlider.CancelDrag();
    }

    private (int Width, int Height) SourceCropSize => _photo is { } photo
        ? (photo.Width, photo.Height) : (_playbackItem?.VideoWidth ?? 0, _playbackItem?.VideoHeight ?? 0);
    private double SourceCropAspect => SourceCropSize is (> 0, > 0) size ? (double)size.Width / size.Height : 1;
    private double DisplayCropAspect => CurrentCrop.InDisplayAxes(SourceCropAspect) ?? 1;
    private (int Width, int Height) DisplayCropSize => CurrentCrop.SwapsAxes
        ? (SourceCropSize.Height, SourceCropSize.Width) : SourceCropSize;

    private void OnCropPresetChecked(object sender, RoutedEventArgs e)
    {
        if (_syncingCropControls || _restoringHistory || sender is not RadioButton { Tag: string name }) return;
        if (!CanEditCrop || name == "CUSTOM")
        {
            SyncCropControls();
            if (CanEditCrop && name == "CUSTOM") OpenCustomCropModal();
            return;
        }

        ApplyCropPreset(name);
        ResumeCropCanvas();
    }

    private void ApplyCropPreset(string name)
    {
        if (!CanEditCrop) return;
        double? ratio = name == "ORIGINAL" ? DisplayCropAspect : CropDefs.First(def => def.Name == name).Ratio;
        CropRegion rect = ratio.HasValue ? CropRegion.Fit(ratio.Value / DisplayCropAspect) : CurrentCrop.DisplayRegion;
        var crop = CurrentCrop with { Preset = name, Ratio = CurrentCrop.InDisplayAxes(ratio), Region = CurrentCrop.ToSourceRegion(rect) };
        if (crop == CurrentCrop) return;
        CommitCrop(crop);
        CropPresetSelected?.Invoke(name);
        CropRectChanged?.Invoke(CropRectNormalized);
    }

    private void OnCustomCropPresetClick(object sender, RoutedEventArgs e)
    {
        if (CanEditCrop && !IsCustomCropModalOpen) OpenCustomCropModal();
    }

    private void OnCropScrollChanged(object sender, ScrollChangedEventArgs e) { }
    private void OnCropLayoutChanged(object sender, SizeChangedEventArgs e) { }

    public void UpdateCropOverlay(bool animate) => UpdatePreviewCropOverlay();

    public void UpdatePreviewCropOverlayVisibility()
    {
        if (CropPreviewOverlay == null) return;
        bool show = ShowCropCanvas && CanEditCrop;
        CropPreviewOverlay.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) UpdatePreviewCropOverlay();
    }

    private Rect CropImageBounds() =>
        ApplyPreviewZoomToRect(UniformImageBounds(CropPreviewOverlay.ActualWidth, CropPreviewOverlay.ActualHeight, DisplayCropAspect));

    private static Rect UniformImageBounds(double width, double height, double aspect)
    {
        double imageWidth = Math.Min(width, height * aspect);
        double imageHeight = Math.Min(height, width / aspect);
        return new Rect((width - imageWidth) / 2, (height - imageHeight) / 2, imageWidth, imageHeight);
    }

    public void UpdatePreviewCropOverlay()
    {
        if (CropPreviewOverlay == null || CropPreviewOverlay.Visibility != Visibility.Visible) return;
        double w = CropPreviewOverlay.ActualWidth;
        double h = CropPreviewOverlay.ActualHeight;
        if (w <= 1 || h <= 1) return;

        var image = CropImageBounds();
        var rect = CropRectNormalized;
        double left = image.X + rect.X * image.Width, top = image.Y + rect.Y * image.Height;
        double rectW = rect.Width * image.Width, rectH = rect.Height * image.Height;
        CropShadePath.Data = new CombinedGeometry(GeometryCombineMode.Exclude,
            new RectangleGeometry(image), new RectangleGeometry(new Rect(left, top, rectW, rectH)));

        Canvas.SetLeft(CropFrameBorder, left);
        Canvas.SetTop(CropFrameBorder, top);
        CropFrameBorder.Width = rectW;
        CropFrameBorder.Height = rectH;

        // Position corner grip thumbs flush with corners (clamped inside overlay at fit zoom so grips never clip;
        // un-clamped when zoomed so grips stay locked to the actual zoomed media corners and clip naturally).
        const double gripSize = 22;
        bool isZoomed = _previewZoom > MinPreviewZoom + 0.001;
        double tlLeft = left - 2, tlTop = top - 2;
        double trLeft = left + rectW - gripSize + 2, trTop = top - 2;
        double blLeft = left - 2, blTop = top + rectH - gripSize + 2;
        double brLeft = left + rectW - gripSize + 2, brTop = top + rectH - gripSize + 2;

        Canvas.SetLeft(CropHandleTopLeft, isZoomed ? tlLeft : Math.Clamp(tlLeft, 0, Math.Max(0, w - gripSize)));
        Canvas.SetTop(CropHandleTopLeft, isZoomed ? tlTop : Math.Clamp(tlTop, 0, Math.Max(0, h - gripSize)));

        Canvas.SetLeft(CropHandleTopRight, isZoomed ? trLeft : Math.Clamp(trLeft, 0, Math.Max(0, w - gripSize)));
        Canvas.SetTop(CropHandleTopRight, isZoomed ? trTop : Math.Clamp(trTop, 0, Math.Max(0, h - gripSize)));

        Canvas.SetLeft(CropHandleBottomLeft, isZoomed ? blLeft : Math.Clamp(blLeft, 0, Math.Max(0, w - gripSize)));
        Canvas.SetTop(CropHandleBottomLeft, isZoomed ? blTop : Math.Clamp(blTop, 0, Math.Max(0, h - gripSize)));

        Canvas.SetLeft(CropHandleBottomRight, isZoomed ? brLeft : Math.Clamp(brLeft, 0, Math.Max(0, w - gripSize)));
        Canvas.SetTop(CropHandleBottomRight, isZoomed ? brTop : Math.Clamp(brTop, 0, Math.Max(0, h - gripSize)));

        // Position 4 midpoint edge grips centered on each edge
        const double hGripW = 28, hGripH = 12;
        const double vGripW = 12, vGripH = 28;
        Canvas.SetLeft(CropHandleTop, left + (rectW - hGripW) / 2);
        Canvas.SetTop(CropHandleTop, top - hGripH / 2);

        Canvas.SetLeft(CropHandleBottom, left + (rectW - hGripW) / 2);
        Canvas.SetTop(CropHandleBottom, top + rectH - hGripH / 2);

        Canvas.SetLeft(CropHandleLeft, left - vGripW / 2);
        Canvas.SetTop(CropHandleLeft, top + (rectH - vGripH) / 2);

        Canvas.SetLeft(CropHandleRight, left + rectW - vGripW / 2);
        Canvas.SetTop(CropHandleRight, top + (rectH - vGripH) / 2);
    }

    private Point CropPointer()
    {
        Rect bounds = CropImageBounds();
        Point point = Mouse.GetPosition(CropPreviewOverlay);
        return new Point((point.X - bounds.X) / Math.Max(1, bounds.Width),
            (point.Y - bounds.Y) / Math.Max(1, bounds.Height));
    }

    private void OnCropHandleDragStarted(object sender, DragStartedEventArgs e)
    {
        if (!CanEditCrop || sender is not Thumb { Tag: string tag } thumb) return;
        _cropDragThumb = thumb;
        _activeCropDragHandle = tag;
        _cropDragStartRect = CurrentCrop.DisplayRegion;
        _cropDragStartPoint = CropPointer();
        BeginCropEdit();
    }

    private void OnCropHandleDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_activeCropDragHandle is not { } handle || !CanEditCrop) return;
        Vector delta = CropPointer() - _cropDragStartPoint;
        var (width, height) = DisplayCropSize;
        _liveCropRegion = _cropDragStartRect.Drag(handle, delta.X, delta.Y, CurrentCrop.InDisplayAxes(CurrentCrop.Ratio) / DisplayCropAspect,
            2.0 / Math.Max(1, width), 2.0 / Math.Max(1, height));
        UpdatePreviewCropOverlay();
        CropRectChanged?.Invoke(CropRectNormalized);
    }

    private void OnCropHandleDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (_cropDragThumb == null) return;
        _cropDragThumb = null;
        _activeCropDragHandle = null;
        var rect = _liveCropRegion;
        _liveCropRegion = null;
        if (!e.Canceled && rect is { } region) CommitCrop(CurrentCrop with { Region = CurrentCrop.ToSourceRegion(region) });
        UpdatePreviewCropOverlay();
        CropRectChanged?.Invoke(CropRectNormalized);
        FinishCropEdit();
    }

    private void OnPreviewCropOverlaySizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdatePreviewCropOverlay();
    }

    // -------------------------------------------------------------------
    // "Use Custom Values" Modal Pop-up
    // -------------------------------------------------------------------
    public void OpenCustomCropModal()
    {
        if (!CanEditCrop || IsCustomCropModalOpen) return;
        if (_isPlaying) SetPreviewPlaying(false, capturePosition: true);
        _isClosingCustomCropModal = false;
        _customCropSource = CropSource;

        int unitIdx = Array.FindIndex(CustomCropUnits, u => string.Equals(u, CustomCropUnit, StringComparison.OrdinalIgnoreCase));
        CustomCropUnitsCombo.SelectedIndex = unitIdx >= 0 ? unitIdx : 0;
        CustomCropWidthTextBox.Text = CustomCropWidthText;
        CustomCropHeightTextBox.Text = CustomCropHeightText;
        ValidateCustomCropInputs();

        CustomCropModalOverlay.BeginAnimation(OpacityProperty, null);
        CustomCropModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        CustomCropModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        CustomCropModalOverlay.Opacity = 0.0;
        CustomCropModalCardScale.ScaleX = 0.94;
        CustomCropModalCardScale.ScaleY = 0.94;
        CustomCropModalOverlay.Visibility = Visibility.Visible;
        CustomCropWidthTextBox.Focus();

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        CustomCropModalOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        CustomCropModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        CustomCropModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    public void CloseCustomCropModal(bool animate = true, bool canceled = true)
    {
        if (_isClosingCustomCropModal || CustomCropModalOverlay.Visibility != Visibility.Visible) return;
        _customCropSource = null;
        if (canceled) CustomCropValuesCanceled?.Invoke();

        if (!animate)
        {
            CustomCropModalOverlay.BeginAnimation(OpacityProperty, null);
            CustomCropModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            CustomCropModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            CustomCropModalOverlay.Visibility = Visibility.Collapsed;
            CustomCropModalOverlay.Opacity = 1.0;
            CustomCropModalCardScale.ScaleX = 1.0;
            CustomCropModalCardScale.ScaleY = 1.0;
            return;
        }

        _isClosingCustomCropModal = true;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fadeOut = new DoubleAnimation(CustomCropModalOverlay.Opacity, 0.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
        fadeOut.Completed += (_, _) =>
        {
            _isClosingCustomCropModal = false;
            CustomCropModalOverlay.Visibility = Visibility.Collapsed;
            CustomCropModalOverlay.BeginAnimation(OpacityProperty, null);
            CustomCropModalOverlay.Opacity = 1.0;
            CustomCropModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            CustomCropModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            CustomCropModalCardScale.ScaleX = 1.0;
            CustomCropModalCardScale.ScaleY = 1.0;
        };
        CustomCropModalOverlay.BeginAnimation(OpacityProperty, fadeOut);
        CustomCropModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        CustomCropModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
    }

    private void OnCustomCropBackdropClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseCustomCropModal(animate: true, canceled: true);
    }

    private void OnCustomCropCardClick(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void OnCustomCropCancelClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        CloseCustomCropModal(animate: true, canceled: true);
    }

    private void OnCustomCropSaveClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_customCropSource == null || _customCropSource != CropSource || !TryReadCustomCrop(out var rect, out double ratio)) return;
        string unit = PendingCustomCropUnit;
        string width = CustomCropWidthTextBox.Text.Trim();
        string height = CustomCropHeightTextBox.Text.Trim();
        CommitCrop(CurrentCrop with { Preset = "CUSTOM", Region = CurrentCrop.ToSourceRegion(rect),
            Ratio = CurrentCrop.InDisplayAxes(ratio), Unit = unit,
            CustomWidth = CurrentCrop.SwapsAxes ? height : width, CustomHeight = CurrentCrop.SwapsAxes ? width : height });
        CropPresetSelected?.Invoke("CUSTOM");
        CropRectChanged?.Invoke(CropRectNormalized);
        CustomCropValuesSaved?.Invoke(new CropCustomValues(unit, width, height));
        CloseCustomCropModal(animate: true, canceled: false);
    }

    private string PendingCustomCropUnit => (CustomCropUnitsCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "Ratio";

    private bool AcceptCustomCropText(TextBox box, string text)
    {
        string next = box.Text.Remove(box.SelectionStart, box.SelectionLength).Insert(box.SelectionStart, text).Trim();
        if (PendingCustomCropUnit == "Pixels") return next.All(char.IsAsciiDigit);
        string separator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        return next.Length == 0 || next == "." || next == separator || TryParseCropNumber(next, out _);
    }

    private static bool TryParseCropNumber(string text, out double value)
    {
        const NumberStyles style = NumberStyles.AllowDecimalPoint;
        return (double.TryParse(text.Trim(), style, CultureInfo.CurrentCulture, out value) ||
            double.TryParse(text.Trim(), style, CultureInfo.InvariantCulture, out value)) && double.IsFinite(value);
    }

    private bool TryReadCustomCrop(out CropRegion rect, out double ratio)
    {
        rect = default;
        ratio = 0;
        var (frameWidth, frameHeight) = DisplayCropSize;
        if (frameWidth <= 0 || frameHeight <= 0 ||
            !TryParseCropNumber(CustomCropWidthTextBox.Text, out double width) || width <= 0 ||
            !TryParseCropNumber(CustomCropHeightTextBox.Text, out double height) || height <= 0) return false;
        ratio = width / height;
        if (!double.IsFinite(ratio) || ratio <= 0) return false;
        if (PendingCustomCropUnit == "Pixels")
        {
            if (!CustomCropWidthTextBox.Text.Trim().All(char.IsAsciiDigit) ||
                !CustomCropHeightTextBox.Text.Trim().All(char.IsAsciiDigit) ||
                width > frameWidth || height > frameHeight) return false;
            double w = width / frameWidth, h = height / frameHeight;
            rect = new((1 - w) / 2, (1 - h) / 2, w, h);
            return true;
        }
        rect = CropRegion.Fit(ratio / DisplayCropAspect);
        return rect.Width * frameWidth >= 1 && rect.Height * frameHeight >= 1;
    }

    private void ValidateCustomCropInputs()
    {
        CustomCropSaveButton.IsEnabled = TryReadCustomCrop(out _, out _);
        CustomCropUnitHint.Text = PendingCustomCropUnit switch
        {
            "Pixels" when CanEditCrop => $"Enter whole numbers up to {DisplayCropSize.Width} × {DisplayCropSize.Height}.",
            "Inches" or "Centimeters" => "These values set the proportions of the crop.",
            _ => "Width and height set the proportions of the crop."
        };
    }
}
