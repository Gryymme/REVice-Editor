using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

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
    public Dictionary<string, double> CropTransformValues { get; } = new(StringComparer.Ordinal)
    {
        ["STRAIGHTEN"] = 0,
        ["VERTICAL"] = 0,
        ["HORIZONTAL"] = 0
    };
    public double StraightenAngle => CropTransformValues["STRAIGHTEN"];
    public double VerticalAngle => CropTransformValues["VERTICAL"];
    public double HorizontalAngle => CropTransformValues["HORIZONTAL"];

    /// <summary>Normalized crop rectangle in [0..1, 0..1] preview-frame coordinates.</summary>
    public Rect CropRectNormalized { get; private set; } = new(0.06, 0.06, 0.88, 0.88);

    /// <summary>Custom values saved from the "Use Custom Values" modal.</summary>
    public string CustomCropUnit { get; private set; } = "Ratio";
    public string CustomCropWidthText { get; private set; } = "";
    public string CustomCropHeightText { get; private set; } = "";
    public bool IsCustomCropModalOpen => CustomCropModalOverlay.Visibility == Visibility.Visible;

    public event Action<string, double>? CropTransformValueChanged;
    public event Action<string>? CropPresetSelected;
    public event Action<Rect>? CropRectChanged;
    public event Action<CropCustomValues>? CustomCropValuesSaved;
    public event Action? CustomCropValuesCanceled;

    private bool _isClosingCustomCropModal;
    private bool _isHoveringGroupSwitch;
    private string? _hoveredGroupSwitchLabel;
    private bool _suppressCropRulerCallback;
    private Rect _cropDragStartRect;
    private Point _cropDragStartPoint;
    private string? _activeCropDragHandle;

    // -------------------------------------------------------------------
    // Build Crop UI rows
    // -------------------------------------------------------------------
    private void BuildCropUI()
    {
        BuildCropTransformButtons();
        BuildCropPresets();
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

        CropTransformButtonsRow.Children.Add(CreateCropGroupDivider(leftMargin: 12, rightMargin: 12));

        var switchBtn = CreateCropGroupSwitchButton(
            actionLabel: "Crop",
            icon: CreateCropOnlyIcon(),
            margin: new Thickness(0),
            onClick: (_, _) => SetCropToolGroup(CropToolGroup.AspectRatio, animate: true));
        CropTransformButtonsRow.Children.Add(switchBtn);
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
            if (string.Equals(name, "CUSTOM", StringComparison.Ordinal))
            {
                // Allow re-clicking CUSTOM to reopen the modal.
                btn.Click += OnCustomCropPresetClick;
            }
            if (btn.IsChecked == true) _selectedCropButton = btn;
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
    }

    private static UIElement CreateCropGroupDivider(double leftMargin, double rightMargin)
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
        ActiveCropGroup = group;
        _isHoveringGroupSwitch = false;
        _hoveredGroupSwitchLabel = null;
        ApplyCropGroupVisuals(animate);
        UpdateCropLabelDisplay();
        UpdatePreviewCropOverlayVisibility();
    }

    private void ApplyCropGroupVisuals(bool animate)
    {
        bool isTransform = ActiveCropGroup == CropToolGroup.Transform;
        CropTransformRowHost.Visibility = isTransform ? Visibility.Visible : Visibility.Collapsed;
        CropPresetsScrollViewer.Visibility = isTransform ? Visibility.Collapsed : Visibility.Visible;

        bool showRuler = isTransform && !string.IsNullOrEmpty(SelectedCropTransform);
        CropRulerSlider.IsHitTestVisible = showRuler;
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
            CropRulerSlider.Value = CropTransformValues.GetValueOrDefault(def.Name);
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
        CropTransformValues[SelectedCropTransform] = clamped;
        CropTransformValueChanged?.Invoke(SelectedCropTransform, clamped);
    }

    private void OnCropRulerKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.D0 or Key.NumPad0)) return;
        CropRulerSlider.CancelDrag();
        CropRulerSlider.Value = 0;
        e.Handled = true;
    }

    private void OnCropPresetChecked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string name) return;
        if (_isLoaded && !_restoringHistory && !string.Equals(SelectedCropPreset, name, StringComparison.Ordinal))
            RecordCurrentStateForUndo();
        SelectedCropPreset = name;
        _selectedCropButton = rb;
        if (_isLoaded)
        {
            UpdateCropLabelDisplay();
            ApplyPresetToPreviewCropRect(name);
            UpdatePreviewCropOverlayVisibility();
            CropPresetSelected?.Invoke(name);
        }
    }

    private void OnCustomCropPresetClick(object sender, RoutedEventArgs e)
    {
        if (_isLoaded && !_restoringHistory)
            OpenCustomCropModal();
    }

    private void OnCropScrollChanged(object sender, ScrollChangedEventArgs e) { }
    private void OnCropLayoutChanged(object sender, SizeChangedEventArgs e) { }

    public void UpdateCropOverlay(bool animate)
    {
        UpdatePreviewCropOverlay();
    }

    // -------------------------------------------------------------------
    // Preview Crop Rectangle Overlay (Apple Photos–style, paused preview)
    // -------------------------------------------------------------------
    public void UpdatePreviewCropOverlayVisibility()
    {
        if (CropPreviewOverlay == null) return;
        bool onCropTab = _activeVisiblePanelIndex == 4 || _selectedSegmentIndex == 4;
        bool shouldShow = onCropTab && ActiveCropGroup == CropToolGroup.AspectRatio && !_isPlaying && HasTimelineClips;
        CropPreviewOverlay.Visibility = shouldShow ? Visibility.Visible : Visibility.Collapsed;
        if (shouldShow)
            UpdatePreviewCropOverlay();
    }

    private void ApplyPresetToPreviewCropRect(string presetName)
    {
        var def = CropDefs.FirstOrDefault(d => string.Equals(d.Name, presetName, StringComparison.Ordinal));
        if (def.Ratio is not { } targetRatio || targetRatio <= 0)
        {
            if (presetName is "FREE" or "ORIGINAL")
            {
                CropRectNormalized = new Rect(0.06, 0.06, 0.88, 0.88);
                UpdatePreviewCropOverlay();
            }
            return;
        }

        double hostW = PreviewMediaHost.ActualWidth;
        double hostH = PreviewMediaHost.ActualHeight;
        double hostAspect = (hostW > 1 && hostH > 1) ? hostW / hostH : 16.0 / 9.0;

        double w, h;
        if (targetRatio >= hostAspect)
        {
            w = 0.9;
            h = w * (hostAspect / targetRatio);
        }
        else
        {
            h = 0.9;
            w = h * (targetRatio / hostAspect);
        }

        w = Math.Clamp(w, 0.1, 0.96);
        h = Math.Clamp(h, 0.1, 0.96);
        double x = (1.0 - w) / 2.0;
        double y = (1.0 - h) / 2.0;
        CropRectNormalized = new Rect(x, y, w, h);
        UpdatePreviewCropOverlay();
        CropRectChanged?.Invoke(CropRectNormalized);
    }

    public void UpdatePreviewCropOverlay()
    {
        if (CropPreviewOverlay == null || CropPreviewOverlay.Visibility != Visibility.Visible) return;
        double w = CropPreviewOverlay.ActualWidth;
        double h = CropPreviewOverlay.ActualHeight;
        if (w <= 1 || h <= 1) return;

        double left = Math.Clamp(CropRectNormalized.Left, 0, 0.95) * w;
        double top = Math.Clamp(CropRectNormalized.Top, 0, 0.95) * h;
        double rectW = Math.Clamp(CropRectNormalized.Width, 0.05, 1.0) * w;
        double rectH = Math.Clamp(CropRectNormalized.Height, 0.05, 1.0) * h;
        if (left + rectW > w) rectW = Math.Max(1, w - left);
        if (top + rectH > h) rectH = Math.Max(1, h - top);

        var cropRect = new Rect(left, top, rectW, rectH);

        // Dimmed outside shading using exclude geometry (zero seam lines)
        CropShadePath.Data = new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(0, 0, w, h)),
            new RectangleGeometry(cropRect));

        Canvas.SetLeft(CropFrameBorder, left);
        Canvas.SetTop(CropFrameBorder, top);
        CropFrameBorder.Width = rectW;
        CropFrameBorder.Height = rectH;

        // Position corner grip thumbs flush with corners (clamped inside overlay so grips never clip)
        const double gripSize = 22;
        Canvas.SetLeft(CropHandleTopLeft, Math.Clamp(left - 2, 0, Math.Max(0, w - gripSize)));
        Canvas.SetTop(CropHandleTopLeft, Math.Clamp(top - 2, 0, Math.Max(0, h - gripSize)));

        Canvas.SetLeft(CropHandleTopRight, Math.Clamp(left + rectW - gripSize + 2, 0, Math.Max(0, w - gripSize)));
        Canvas.SetTop(CropHandleTopRight, Math.Clamp(top - 2, 0, Math.Max(0, h - gripSize)));

        Canvas.SetLeft(CropHandleBottomLeft, Math.Clamp(left - 2, 0, Math.Max(0, w - gripSize)));
        Canvas.SetTop(CropHandleBottomLeft, Math.Clamp(top + rectH - gripSize + 2, 0, Math.Max(0, h - gripSize)));

        Canvas.SetLeft(CropHandleBottomRight, Math.Clamp(left + rectW - gripSize + 2, 0, Math.Max(0, w - gripSize)));
        Canvas.SetTop(CropHandleBottomRight, Math.Clamp(top + rectH - gripSize + 2, 0, Math.Max(0, h - gripSize)));

        // Position 4 midpoint edge grips centered on each edge
        const double hGripW = 28, hGripH = 12;
        const double vGripW = 12, vGripH = 28;
        Canvas.SetLeft(CropHandleTop, Math.Clamp(left + (rectW - hGripW) / 2.0, 0, Math.Max(0, w - hGripW)));
        Canvas.SetTop(CropHandleTop, Math.Clamp(top - hGripH / 2.0, 0, Math.Max(0, h - hGripH)));

        Canvas.SetLeft(CropHandleBottom, Math.Clamp(left + (rectW - hGripW) / 2.0, 0, Math.Max(0, w - hGripW)));
        Canvas.SetTop(CropHandleBottom, Math.Clamp(top + rectH - hGripH / 2.0, 0, Math.Max(0, h - hGripH)));

        Canvas.SetLeft(CropHandleLeft, Math.Clamp(left - vGripW / 2.0, 0, Math.Max(0, w - vGripW)));
        Canvas.SetTop(CropHandleLeft, Math.Clamp(top + (rectH - vGripH) / 2.0, 0, Math.Max(0, h - vGripH)));

        Canvas.SetLeft(CropHandleRight, Math.Clamp(left + rectW - vGripW / 2.0, 0, Math.Max(0, w - vGripW)));
        Canvas.SetTop(CropHandleRight, Math.Clamp(top + (rectH - vGripH) / 2.0, 0, Math.Max(0, h - vGripH)));
    }

    private void OnCropHandleDragStarted(object sender, DragStartedEventArgs e)
    {
        _activeCropDragHandle = (sender as FrameworkElement)?.Tag as string;
        _cropDragStartRect = CropRectNormalized;
        _cropDragStartPoint = Mouse.GetPosition(CropPreviewOverlay);
    }

    private void OnCropHandleDragDelta(object sender, DragDeltaEventArgs e)
    {
        double w = CropPreviewOverlay.ActualWidth;
        double h = CropPreviewOverlay.ActualHeight;
        if (w <= 1 || h <= 1 || _activeCropDragHandle == null) return;

        Point cur = Mouse.GetPosition(CropPreviewOverlay);
        double dx = (cur.X - _cropDragStartPoint.X) / w;
        double dy = (cur.Y - _cropDragStartPoint.Y) / h;

        double left = _cropDragStartRect.Left;
        double top = _cropDragStartRect.Top;
        double right = _cropDragStartRect.Right;
        double bottom = _cropDragStartRect.Bottom;
        const double minSize = 0.1;

        switch (_activeCropDragHandle)
        {
            case "TL":
                left = Math.Clamp(left + dx, 0, right - minSize);
                top = Math.Clamp(top + dy, 0, bottom - minSize);
                break;
            case "TR":
                right = Math.Clamp(right + dx, left + minSize, 1);
                top = Math.Clamp(top + dy, 0, bottom - minSize);
                break;
            case "BL":
                left = Math.Clamp(left + dx, 0, right - minSize);
                bottom = Math.Clamp(bottom + dy, top + minSize, 1);
                break;
            case "BR":
                right = Math.Clamp(right + dx, left + minSize, 1);
                bottom = Math.Clamp(bottom + dy, top + minSize, 1);
                break;
            case "T":
                top = Math.Clamp(top + dy, 0, bottom - minSize);
                break;
            case "B":
                bottom = Math.Clamp(bottom + dy, top + minSize, 1);
                break;
            case "L":
                left = Math.Clamp(left + dx, 0, right - minSize);
                break;
            case "R":
                right = Math.Clamp(right + dx, left + minSize, 1);
                break;
            case "MOVE":
                double cw = right - left;
                double ch = bottom - top;
                left = Math.Clamp(left + dx, 0, 1 - cw);
                top = Math.Clamp(top + dy, 0, 1 - ch);
                right = left + cw;
                bottom = top + ch;
                break;
        }

        CropRectNormalized = new Rect(left, top, right - left, bottom - top);
        UpdatePreviewCropOverlay();
        CropRectChanged?.Invoke(CropRectNormalized);
    }

    private void OnCropHandleDragCompleted(object sender, DragCompletedEventArgs e)
    {
        _activeCropDragHandle = null;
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
        if (_isPlaying) SetPreviewPlaying(false);
        _isClosingCustomCropModal = false;

        int unitIdx = Array.FindIndex(CustomCropUnits, u => string.Equals(u, CustomCropUnit, StringComparison.OrdinalIgnoreCase));
        CustomCropUnitsCombo.SelectedIndex = unitIdx >= 0 ? unitIdx : 0;
        CustomCropWidthTextBox.Text = CustomCropWidthText;
        CustomCropHeightTextBox.Text = CustomCropHeightText;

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
        string unit = (CustomCropUnitsCombo.SelectedItem as ComboBoxItem)?.Content as string ?? "Ratio";
        string width = CustomCropWidthTextBox.Text.Trim();
        string height = CustomCropHeightTextBox.Text.Trim();
        CustomCropUnit = unit;
        CustomCropWidthText = width;
        CustomCropHeightText = height;
        CustomCropValuesSaved?.Invoke(new CropCustomValues(unit, width, height));
        CloseCustomCropModal(animate: true, canceled: false);
    }
}
