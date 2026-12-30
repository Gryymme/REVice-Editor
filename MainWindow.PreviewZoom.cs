using System;
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace REViceEditor;

public partial class MainWindow
{
    public const double MinPreviewZoom = 1.0;
    public const double MaxPreviewZoom = 8.0;
    private const double PreviewZoomStepBase = 1.18;

    private static readonly Lazy<Cursor> GrabCursorLazy = new(() => CreateHandCursor(closed: false));
    private static readonly Lazy<Cursor> GrabbingCursorLazy = new(() => CreateHandCursor(closed: true));

    private double _previewZoom = MinPreviewZoom;
    private double _previewPanX;
    private double _previewPanY;
    private Size _lastPreviewViewportSize;
    private bool _isPanningPreview;
    private Point _panStartPoint;
    private double _panStartX;
    private double _panStartY;
    private DispatcherTimer? _previewZoomBadgeTimer;
    private bool _previewZoomBadgeShowing;
    private DispatcherTimer? _zoomPillCollapseTimer;
    private bool _zoomPillExpanded;
    private int _zoomPillAnimVersion;
    private const double ZoomPillPercentExpandedWidth = 48.0;
    private bool _isEditingZoomPercent;
    private double _zoomBeforeInlineEdit = 1.0;

    public double PreviewZoom => _previewZoom;
    public Point PreviewPan => new(_previewPanX, _previewPanY);
    public bool IsPanningPreview => _isPanningPreview;
    public bool IsPreviewZoomed => _previewZoom > MinPreviewZoom + 0.001;
    public bool IsPreviewZoomBadgeVisible => PreviewZoomBadge?.Visibility == Visibility.Visible && _previewZoomBadgeShowing;
    public string PreviewZoomBadgeLabel => PreviewZoomBadgeText?.Text ?? "";
    public bool IsPreviewZoomPillExpanded => _zoomPillExpanded;
    public string PreviewZoomPillPercentLabel => PreviewZoomPillPercentText?.Text ?? "";
    public double PreviewZoomPillPercentWidth => PreviewZoomPillPercentHost?.Width ?? 0;
    public bool IsEditingPreviewZoomPercent => _isEditingZoomPercent;
    public double PreviewZoomPillDividerOpacity => PreviewZoomPillDivider?.Opacity ?? 1.0;

    private bool IsAnyOverlayOpenForPreviewZoom() =>
        ExportProgressModalOverlay.Visibility == Visibility.Visible ||
        SaveVideoModalOverlay.Visibility == Visibility.Visible ||
        SaveFrameModalOverlay.Visibility == Visibility.Visible ||
        AdjustSpeedModalOverlay.Visibility == Visibility.Visible ||
        CustomCropModalOverlay.Visibility == Visibility.Visible ||
        CustomValueModalOverlay.Visibility == Visibility.Visible ||
        AddVideoModalOverlay.Visibility == Visibility.Visible ||
        CancelConfirmOverlay.Visibility == Visibility.Visible ||
        OpenConfirmOverlay.Visibility == Visibility.Visible ||
        MainMenuPopupOverlay.Visibility == Visibility.Visible ||
        ContextMenuOverlay.Visibility == Visibility.Visible;

    private void OnPreviewStageMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!HasPreviewMedia || IsEmptyMode || IsAnyOverlayOpenForPreviewZoom() || e.Delta == 0)
            return;

        Point anchor = e.GetPosition(PreviewViewport);
        bool fine = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        ApplyPreviewZoomWheel(e.Delta, anchor, fineStep: fine);
        e.Handled = true;
    }

    private void OnPreviewZoomOutClick(object sender, RoutedEventArgs e) => StepPreviewZoom(zoomIn: false);
    private void OnPreviewZoomInClick(object sender, RoutedEventArgs e) => StepPreviewZoom(zoomIn: true);

    private void UpdatePreviewZoomButtons()
    {
        bool hasMedia = HasPreviewMedia && !IsEmptyMode;
        if (PreviewZoomOutButton != null)
            PreviewZoomOutButton.IsEnabled = hasMedia && IsPreviewZoomed;
        if (PreviewZoomInButton != null)
            PreviewZoomInButton.IsEnabled = hasMedia && _previewZoom < MaxPreviewZoom - 0.001;
    }

    private void OnPreviewStageSizeChanged(object sender, SizeChangedEventArgs e) => UpdatePreviewBoxSize();

    public void UpdatePreviewBoxSize()
    {
        if (PreviewStage == null || PreviewViewport == null) return;
        double availW = PreviewStage.ActualWidth;
        double availH = PreviewStage.ActualHeight;
        if (availW <= 1 || availH <= 1) return;

        if (!HasPreviewMedia || IsEmptyMode)
        {
            PreviewViewport.Width = double.NaN;
            PreviewViewport.Height = double.NaN;
            UpdatePreviewViewportClip();
            return;
        }

        double aspect = SourceCropAspect;
        if (CurrentCrop.SwapsAxes && aspect > 0) aspect = 1.0 / aspect;
        if (aspect <= 0 || !double.IsFinite(aspect)) aspect = 1.0;

        double fitW = Math.Min(availW, availH * aspect);
        double fitH = Math.Min(availH, availW / aspect);
        PreviewViewport.Width = Math.Max(1, fitW);
        PreviewViewport.Height = Math.Max(1, fitH);
        UpdatePreviewViewportClip();
        UpdatePreviewZoomButtons();
    }

    public void ApplyPreviewZoomWheel(int delta, Point anchorInViewport, bool fineStep = false)
    {
        if (delta == 0) return;
        if (fineStep)
        {
            int points = delta > 0 ? Math.Max(1, (int)Math.Round(delta / 120.0)) : Math.Min(-1, (int)Math.Round(delta / 120.0));
            double nextPct = Math.Clamp(Math.Round(_previewZoom * 100.0) + points, MinPreviewZoom * 100.0, MaxPreviewZoom * 100.0);
            SetPreviewZoom(nextPct / 100.0, anchorInViewport, showFeedback: true);
            return;
        }
        double factor = Math.Pow(PreviewZoomStepBase, delta / 120.0);
        SetPreviewZoom(_previewZoom * factor, anchorInViewport, showFeedback: true);
    }

    public void StepPreviewZoom(bool zoomIn, bool fineStep = false)
    {
        if (!HasPreviewMedia || IsEmptyMode) return;
        Point center = new(PreviewViewport.ActualWidth / 2.0, PreviewViewport.ActualHeight / 2.0);
        if (fineStep)
        {
            double nextPct = Math.Clamp(Math.Round(_previewZoom * 100.0) + (zoomIn ? 1 : -1), MinPreviewZoom * 100.0, MaxPreviewZoom * 100.0);
            SetPreviewZoom(nextPct / 100.0, center, showFeedback: true);
            return;
        }
        double factor = zoomIn ? PreviewZoomStepBase : 1.0 / PreviewZoomStepBase;
        SetPreviewZoom(_previewZoom * factor, center, showFeedback: true);
    }

    public void SetPreviewZoom(double zoom, Point? anchorInViewport = null, bool showFeedback = false)
    {
        double vw = PreviewViewport.ActualWidth;
        double vh = PreviewViewport.ActualHeight;
        double nextZoom = Math.Clamp(zoom, MinPreviewZoom, MaxPreviewZoom);
        if (nextZoom <= MinPreviewZoom + 0.001)
        {
            ResetPreviewZoom(showFeedback: showFeedback);
            return;
        }

        double prevZoom = _previewZoom;
        Point anchor = anchorInViewport ?? new Point(vw / 2.0, vh / 2.0);
        double ratio = nextZoom / prevZoom;
        double nextPanX = anchor.X - (anchor.X - _previewPanX) * ratio;
        double nextPanY = anchor.Y - (anchor.Y - _previewPanY) * ratio;

        _previewZoom = nextZoom;
        (_previewPanX, _previewPanY) = ClampPreviewPan(nextPanX, nextPanY, nextZoom, vw, vh);
        ApplyPreviewZoomTransform();
        UpdatePreviewCursor();
        UpdatePreviewZoomButtons();
        UpdatePreviewZoomPillPercent(isZoomed: true, showFeedback: showFeedback);
        if (showFeedback) ShowPreviewZoomBadge();
    }

    public void SetPreviewPan(double panX, double panY)
    {
        (_previewPanX, _previewPanY) = ClampPreviewPan(panX, panY, _previewZoom, PreviewViewport.ActualWidth, PreviewViewport.ActualHeight);
        ApplyPreviewZoomTransform();
    }

    public void ResetPreviewZoom(bool showFeedback = false)
    {
        EndPreviewPan();
        bool changed = Math.Abs(_previewZoom - MinPreviewZoom) >= 0.0001 ||
                       Math.Abs(_previewPanX) >= 0.01 ||
                       Math.Abs(_previewPanY) >= 0.01;
        _previewZoom = MinPreviewZoom;
        _previewPanX = 0;
        _previewPanY = 0;
        if (changed)
            ApplyPreviewZoomTransform();
        else
            UpdatePreviewViewportClip();
        UpdatePreviewCursor();
        UpdatePreviewZoomButtons();
        UpdatePreviewZoomPillPercent(isZoomed: false, showFeedback: showFeedback);
        if (showFeedback) ShowPreviewZoomBadge();
    }

    private void OnPreviewZoomPercentClick(object sender, RoutedEventArgs e)
    {
        if (!HasPreviewMedia || IsEmptyMode || !_zoomPillExpanded) return;
        BeginPreviewZoomPercentEdit();
    }

    public void BeginPreviewZoomPercentEdit()
    {
        if (_isEditingZoomPercent || PreviewZoomPillEditHost == null || PreviewZoomPillTextBox == null) return;
        _isEditingZoomPercent = true;
        _zoomBeforeInlineEdit = _previewZoom;
        _zoomPillCollapseTimer?.Stop();
        SetPreviewZoomDividerOpacity(0.0, animate: true);
        PreviewZoomPillPercentButton.Visibility = Visibility.Collapsed;
        PreviewZoomPillTextBox.Text = $"{Math.Round(_previewZoom * 100.0):0}";
        PreviewZoomPillEditHost.Visibility = Visibility.Visible;
        PreviewZoomPillTextBox.Focus();
        PreviewZoomPillTextBox.SelectAll();
    }

    public void CommitPreviewZoomPercentEdit()
    {
        if (!_isEditingZoomPercent || PreviewZoomPillEditHost == null || PreviewZoomPillTextBox == null) return;
        string raw = PreviewZoomPillTextBox.Text.Trim();
        _isEditingZoomPercent = false;
        PreviewZoomPillEditHost.Visibility = Visibility.Collapsed;
        PreviewZoomPillPercentButton.Visibility = Visibility.Visible;

        if (TryParsePreviewZoomPercent(raw, out int pct))
        {
            Point center = new(PreviewViewport.ActualWidth / 2.0, PreviewViewport.ActualHeight / 2.0);
            SetPreviewZoom(pct / 100.0, center, showFeedback: true);
        }
        else
        {
            PreviewZoomPillPercentText.Text = $"{Math.Round(_previewZoom * 100.0):0}%";
            if (!IsPreviewZoomed)
                StartZoomPillCollapseDelay();
        }
    }

    public void CancelPreviewZoomPercentEdit()
    {
        if (!_isEditingZoomPercent || PreviewZoomPillEditHost == null) return;
        _isEditingZoomPercent = false;
        PreviewZoomPillEditHost.Visibility = Visibility.Collapsed;
        PreviewZoomPillPercentButton.Visibility = Visibility.Visible;
        Point center = new(PreviewViewport.ActualWidth / 2.0, PreviewViewport.ActualHeight / 2.0);
        SetPreviewZoom(_zoomBeforeInlineEdit, center, showFeedback: false);
        if (!IsPreviewZoomed)
            StartZoomPillCollapseDelay();
    }

    private static bool TryParsePreviewZoomPercent(string text, out int percent)
    {
        percent = 0;
        if (string.IsNullOrEmpty(text) || !text.All(char.IsAsciiDigit)) return false;
        return int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out percent)
            && percent >= (int)(MinPreviewZoom * 100) && percent <= (int)(MaxPreviewZoom * 100);
    }

    private void OnPreviewZoomTextInput(object sender, TextCompositionEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text) || !e.Text.All(char.IsAsciiDigit))
            e.Handled = true;
    }

    private void OnPreviewZoomTextPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(DataFormats.Text))
        {
            e.CancelCommand();
            return;
        }
        string pasted = (e.DataObject.GetData(DataFormats.Text) as string ?? "").Trim();
        if (string.IsNullOrEmpty(pasted) || !pasted.All(char.IsAsciiDigit))
        {
            e.CancelCommand();
            return;
        }
        if (PreviewZoomPillTextBox != null)
        {
            string proposed = PreviewZoomPillTextBox.Text
                .Remove(PreviewZoomPillTextBox.SelectionStart, PreviewZoomPillTextBox.SelectionLength)
                .Insert(PreviewZoomPillTextBox.SelectionStart, pasted);
            if (!TryParsePreviewZoomPercent(proposed, out _))
                e.CancelCommand();
        }
    }

    private void OnPreviewZoomTextKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitPreviewZoomPercentEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelPreviewZoomPercentEdit();
            e.Handled = true;
        }
    }

    private void OnPreviewZoomTextLostFocus(object sender, RoutedEventArgs e) => CommitPreviewZoomPercentEdit();

    private void SetPreviewZoomDividerOpacity(double target, bool animate, TimeSpan? duration = null)
    {
        if (PreviewZoomPillDivider == null) return;
        double cur = PreviewZoomPillDivider.Opacity;
        PreviewZoomPillDivider.BeginAnimation(OpacityProperty, null);
        PreviewZoomPillDivider.Opacity = cur;
        if (!animate)
        {
            PreviewZoomPillDivider.Opacity = target;
            return;
        }
        var ease = new CubicEase { EasingMode = target < cur ? EasingMode.EaseOut : EasingMode.EaseInOut };
        PreviewZoomPillDivider.BeginAnimation(OpacityProperty,
            new DoubleAnimation(cur, target, duration ?? TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
    }

    private void StartZoomPillCollapseDelay()
    {
        if (_isEditingZoomPercent) return;
        if (_zoomPillCollapseTimer == null)
        {
            _zoomPillCollapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2000) };
            _zoomPillCollapseTimer.Tick += (_, _) =>
            {
                _zoomPillCollapseTimer.Stop();
                if (IsPreviewZoomed || _isEditingZoomPercent) return;
                CollapsePreviewZoomPillPercent();
            };
        }
        _zoomPillCollapseTimer.Stop();
        _zoomPillCollapseTimer.Start();
    }

    private void UpdatePreviewZoomPillPercent(bool isZoomed, bool showFeedback)
    {
        if (PreviewZoomPillPercentHost == null || PreviewZoomPillPercentText == null) return;

        string pct = $"{Math.Round(_previewZoom * 100.0):0}%";
        PreviewZoomPillPercentText.Text = pct;

        if (isZoomed)
        {
            _zoomPillCollapseTimer?.Stop();
            SetPreviewZoomDividerOpacity(0.0, animate: true);
            if (!_zoomPillExpanded)
            {
                _zoomPillExpanded = true;
                int ver = ++_zoomPillAnimVersion;
                double curW = PreviewZoomPillPercentHost.Width;
                double curOp = PreviewZoomPillPercentText.Opacity;
                PreviewZoomPillPercentHost.BeginAnimation(FrameworkElement.WidthProperty, null);
                PreviewZoomPillPercentHost.Width = curW;
                PreviewZoomPillPercentText.BeginAnimation(OpacityProperty, null);
                PreviewZoomPillPercentText.Opacity = curOp;

                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                var expand = new DoubleAnimation(curW, ZoomPillPercentExpandedWidth, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease };
                expand.Completed += (_, _) =>
                {
                    if (ver != _zoomPillAnimVersion || !_zoomPillExpanded) return;
                    PreviewZoomPillPercentText.BeginAnimation(OpacityProperty,
                        new DoubleAnimation(PreviewZoomPillPercentText.Opacity, 1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
                };
                PreviewZoomPillPercentHost.BeginAnimation(FrameworkElement.WidthProperty, expand);
                SlideGearWithZoomPill(ZoomPillPercentExpandedWidth, TimeSpan.FromMilliseconds(180), ease);
            }
            else
            {
                _zoomPillAnimVersion++;
                double curW = PreviewZoomPillPercentHost.Width;
                PreviewZoomPillPercentHost.BeginAnimation(FrameworkElement.WidthProperty, null);
                PreviewZoomPillPercentHost.Width = ZoomPillPercentExpandedWidth;
                if (Math.Abs(curW - ZoomPillPercentExpandedWidth) > 0.5)
                    SlideGearWithZoomPill(ZoomPillPercentExpandedWidth, TimeSpan.FromMilliseconds(120), new CubicEase { EasingMode = EasingMode.EaseOut });
                PreviewZoomPillPercentText.BeginAnimation(OpacityProperty, null);
                PreviewZoomPillPercentText.Opacity = 1.0;
            }
            return;
        }

        if (!showFeedback)
        {
            _zoomPillCollapseTimer?.Stop();
            _zoomPillAnimVersion++;
            _zoomPillExpanded = false;
            if (_isEditingZoomPercent) CancelPreviewZoomPercentEdit();
            PreviewZoomPillPercentHost.BeginAnimation(FrameworkElement.WidthProperty, null);
            PreviewZoomPillPercentHost.Width = 0;
            PreviewZoomPillPercentText.BeginAnimation(OpacityProperty, null);
            PreviewZoomPillPercentText.Opacity = 0;
            SetPreviewZoomDividerOpacity(1.0, animate: false);
            return;
        }

        SetPreviewZoomDividerOpacity(0.0, animate: true);
        if (!_zoomPillExpanded)
        {
            _zoomPillExpanded = true;
            int ver = ++_zoomPillAnimVersion;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var expand = new DoubleAnimation(PreviewZoomPillPercentHost.Width, ZoomPillPercentExpandedWidth, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };
            expand.Completed += (_, _) =>
            {
                if (ver != _zoomPillAnimVersion || !_zoomPillExpanded) return;
                PreviewZoomPillPercentText.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(PreviewZoomPillPercentText.Opacity, 1.0, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
            };
            PreviewZoomPillPercentHost.BeginAnimation(FrameworkElement.WidthProperty, expand);
            SlideGearWithZoomPill(ZoomPillPercentExpandedWidth, TimeSpan.FromMilliseconds(160), ease);
        }
        else
        {
            _zoomPillAnimVersion++;
            PreviewZoomPillPercentText.BeginAnimation(OpacityProperty, null);
            PreviewZoomPillPercentText.Opacity = 1.0;
        }

        StartZoomPillCollapseDelay();
    }

    private void CollapsePreviewZoomPillPercent()
    {
        if (!_zoomPillExpanded || _isEditingZoomPercent || PreviewZoomPillPercentHost == null || PreviewZoomPillPercentText == null) return;
        _zoomPillExpanded = false;
        int ver = ++_zoomPillAnimVersion;
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var contractDur = TimeSpan.FromMilliseconds(180);

        double curOp = PreviewZoomPillPercentText.Opacity;
        PreviewZoomPillPercentText.BeginAnimation(OpacityProperty, null);
        PreviewZoomPillPercentText.Opacity = curOp;
        var fadeOut = new DoubleAnimation(curOp, 0.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
        fadeOut.Completed += (_, _) =>
        {
            if (ver != _zoomPillAnimVersion || _zoomPillExpanded || _isEditingZoomPercent) return;
            double curW = PreviewZoomPillPercentHost.Width;
            PreviewZoomPillPercentHost.BeginAnimation(FrameworkElement.WidthProperty, null);
            PreviewZoomPillPercentHost.Width = curW;
            PreviewZoomPillPercentHost.BeginAnimation(FrameworkElement.WidthProperty,
                new DoubleAnimation(curW, 0.0, contractDur) { EasingFunction = ease });
            SetPreviewZoomDividerOpacity(1.0, animate: true, duration: contractDur);
            SlideGearWithZoomPill(0.0, contractDur, ease);
        };
        PreviewZoomPillPercentText.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void OnPreviewZoomPillSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_historyPillVisible || PreviewZoomPill.Visibility != Visibility.Visible || ThemeGearTransform == null)
            return;
        double liveX = PreviewZoomPillTransform.X + e.NewSize.Width + HistoryPillGap;
        ThemeGearTransform.BeginAnimation(TranslateTransform.XProperty, null);
        ThemeGearTransform.X = liveX;
    }

    private void SlideGearWithZoomPill(double targetPercentWidth, TimeSpan duration, IEasingFunction easing)
    {
        if (!_historyPillVisible || ThemeGearTransform == null || PreviewZoomPill == null) return;
        double baseZoomWidth = PreviewZoomPill.ActualWidth > 0 && PreviewZoomPillPercentHost != null
            ? Math.Max(0, PreviewZoomPill.ActualWidth - PreviewZoomPillPercentHost.ActualWidth)
            : HistoryPillSlotWidth;
        double targetX = PreviewZoomPillTransform.X + baseZoomWidth + targetPercentWidth + HistoryPillGap;

        double curX = ThemeGearTransform.X;
        ThemeGearTransform.BeginAnimation(TranslateTransform.XProperty, null);
        ThemeGearTransform.X = curX;
        ThemeGearTransform.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(curX, targetX, duration) { EasingFunction = easing });
    }

    public void ShowPreviewZoomBadge()
    {
        if (PreviewZoomBadge == null || PreviewZoomBadgeText == null || PreviewZoomBadgeTransform == null)
            return;

        PreviewZoomBadgeText.Text = $"{Math.Round(_previewZoom * 100.0):0}%";

        if (_previewZoomBadgeTimer == null)
        {
            _previewZoomBadgeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            _previewZoomBadgeTimer.Tick += (_, _) =>
            {
                _previewZoomBadgeTimer.Stop();
                HidePreviewZoomBadge();
            };
        }
        _previewZoomBadgeTimer.Stop();

        bool wasActive = _previewZoomBadgeShowing && PreviewZoomBadge.Visibility == Visibility.Visible;
        _previewZoomBadgeShowing = true;
        PreviewZoomBadge.Visibility = Visibility.Visible;

        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        if (wasActive)
        {
            // Keep visible without flickering or restarting the upward slide on rapid inputs.
            double currentOpacity = PreviewZoomBadge.Opacity;
            PreviewZoomBadge.BeginAnimation(OpacityProperty, null);
            PreviewZoomBadgeTransform.BeginAnimation(TranslateTransform.YProperty, null);
            PreviewZoomBadgeTransform.Y = 0;
            if (currentOpacity < 0.98)
                PreviewZoomBadge.BeginAnimation(OpacityProperty, new DoubleAnimation(currentOpacity, 1.0, TimeSpan.FromMilliseconds(80)) { EasingFunction = easeOut });
            else
                PreviewZoomBadge.Opacity = 1.0;
        }
        else
        {
            PreviewZoomBadge.BeginAnimation(OpacityProperty, null);
            PreviewZoomBadgeTransform.BeginAnimation(TranslateTransform.YProperty, null);
            PreviewZoomBadge.Opacity = 0.0;
            PreviewZoomBadgeTransform.Y = 6.0;
            PreviewZoomBadge.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(120)) { EasingFunction = easeOut });
            PreviewZoomBadgeTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6.0, 0.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = easeOut });
        }

        _previewZoomBadgeTimer.Start();
    }

    private void HidePreviewZoomBadge()
    {
        if (PreviewZoomBadge == null || !_previewZoomBadgeShowing) return;
        _previewZoomBadgeShowing = false;
        var fadeOut = new DoubleAnimation(PreviewZoomBadge.Opacity, 0.0, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (!_previewZoomBadgeShowing && PreviewZoomBadge != null)
            {
                PreviewZoomBadge.Visibility = Visibility.Collapsed;
                PreviewZoomBadge.BeginAnimation(OpacityProperty, null);
                PreviewZoomBadge.Opacity = 0.0;
            }
        };
        PreviewZoomBadge.BeginAnimation(OpacityProperty, fadeOut);
    }

    public void BeginPreviewPan(Point startInViewport)
    {
        if (!IsPreviewZoomed) return;
        _isPanningPreview = true;
        _panStartPoint = startInViewport;
        _panStartX = _previewPanX;
        _panStartY = _previewPanY;
        UpdatePreviewCursor();
    }

    public void UpdatePreviewPan(Point currentInViewport)
    {
        if (!_isPanningPreview) return;
        Vector delta = currentInViewport - _panStartPoint;
        (_previewPanX, _previewPanY) = ClampPreviewPan(
            _panStartX + delta.X,
            _panStartY + delta.Y,
            _previewZoom,
            PreviewViewport.ActualWidth,
            PreviewViewport.ActualHeight);
        ApplyPreviewZoomTransform();
    }

    public void EndPreviewPan()
    {
        if (!_isPanningPreview) return;
        _isPanningPreview = false;
        if (PreviewViewport != null && PreviewViewport.IsMouseCaptured)
            PreviewViewport.ReleaseMouseCapture();
        UpdatePreviewCursor();
    }

    private void OnPreviewViewportMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!HasPreviewMedia || IsEmptyMode || IsAnyOverlayOpenForPreviewZoom() || !IsPreviewZoomed)
            return;

        // Crop handles and move thumbs always take priority over preview panning.
        if (FindAncestor<Thumb>(e.OriginalSource as DependencyObject) != null)
            return;

        BeginPreviewPan(e.GetPosition(PreviewViewport));
        PreviewViewport.CaptureMouse();
        e.Handled = true;
    }

    private void OnPreviewViewportMouseMove(object sender, MouseEventArgs e)
    {
        if (_isPanningPreview)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                EndPreviewPan();
                return;
            }
            UpdatePreviewPan(e.GetPosition(PreviewViewport));
            e.Handled = true;
            return;
        }
        UpdatePreviewCursor();
    }

    private void OnPreviewViewportMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPanningPreview) return;
        EndPreviewPan();
        e.Handled = true;
    }

    private void OnPreviewViewportLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_isPanningPreview)
            EndPreviewPan();
    }

    private void OnPreviewViewportMouseLeave(object sender, MouseEventArgs e)
    {
        if (!_isPanningPreview)
            UpdatePreviewCursor();
    }

    private void UpdatePreviewCursor()
    {
        if (PreviewViewport == null) return;
        if (_isPanningPreview)
            PreviewViewport.Cursor = GrabbingCursorLazy.Value;
        else if (HasPreviewMedia && !IsEmptyMode && IsPreviewZoomed)
            PreviewViewport.Cursor = GrabCursorLazy.Value;
        else
            PreviewViewport.Cursor = null;
    }

    private static (double X, double Y) ClampPreviewPan(double panX, double panY, double zoom, double vw, double vh)
    {
        if (zoom <= MinPreviewZoom + 0.001 || vw <= 0 || vh <= 0)
            return (0, 0);

        double minX = vw * (1.0 - zoom);
        double minY = vh * (1.0 - zoom);
        return (Math.Clamp(panX, minX, 0), Math.Clamp(panY, minY, 0));
    }

    private void ApplyPreviewZoomTransform()
    {
        if (PreviewZoomScale == null || PreviewZoomTranslate == null) return;
        PreviewZoomScale.ScaleX = _previewZoom;
        PreviewZoomScale.ScaleY = _previewZoom;
        PreviewZoomTranslate.X = _previewPanX;
        PreviewZoomTranslate.Y = _previewPanY;
        UpdatePreviewViewportClip();
        UpdatePreviewCropOverlay();
    }

    private void UpdatePreviewViewportClip()
    {
        if (PreviewViewport == null) return;
        double cornerRadius = IsPreviewZoomed ? 12.0 : 0.0;
        if (PopulatedPreviewLayer != null)
            PopulatedPreviewLayer.CornerRadius = new CornerRadius(cornerRadius);

        double w = PreviewViewport.ActualWidth > 0 ? PreviewViewport.ActualWidth : PreviewViewport.Width;
        double h = PreviewViewport.ActualHeight > 0 ? PreviewViewport.ActualHeight : PreviewViewport.Height;
        if (double.IsNaN(w) || double.IsNaN(h) || w <= 0 || h <= 0)
        {
            PreviewViewport.Clip = null;
            return;
        }
        PreviewViewport.Clip = new RectangleGeometry(new Rect(0, 0, w, h), cornerRadius, cornerRadius);
    }

    private void OnPreviewViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double vw = e.NewSize.Width;
        double vh = e.NewSize.Height;
        if (IsPreviewZoomed && _lastPreviewViewportSize.Width > 0 && _lastPreviewViewportSize.Height > 0 && vw > 0 && vh > 0)
        {
            double scaleX = vw / _lastPreviewViewportSize.Width;
            double scaleY = vh / _lastPreviewViewportSize.Height;
            (_previewPanX, _previewPanY) = ClampPreviewPan(_previewPanX * scaleX, _previewPanY * scaleY, _previewZoom, vw, vh);
            ApplyPreviewZoomTransform();
        }
        else
        {
            UpdatePreviewViewportClip();
        }
        _lastPreviewViewportSize = e.NewSize;
    }

    internal Rect ApplyPreviewZoomToRect(Rect localRect) => new(
        localRect.X * _previewZoom + _previewPanX,
        localRect.Y * _previewZoom + _previewPanY,
        localRect.Width * _previewZoom,
        localRect.Height * _previewZoom);

    /// <summary>
    /// Builds a crisp 16×16 monochrome Win32 .cur stream in memory for open-hand (grab) and closed-hand (grabbing) cursors.
    /// </summary>
    private static Cursor CreateHandCursor(bool closed)
    {
        try
        {
            string[] rows = closed
                ? [
                    "................",
                    "................",
                    "................",
                    ".....##.##.#....",
                    "....#XX#XX#X#...",
                    "...#XXXXXXXX#...",
                    "..##XXXXXXXX#...",
                    ".#X#XXXXXXXX#...",
                    ".#XXXXXXXXXX#...",
                    "..#XXXXXXXXX#...",
                    "...#XXXXXXX#....",
                    "...#XXXXXXX#....",
                    "....#XXXXX#.....",
                    "....#XXXXX#.....",
                    ".....#####......",
                    "................"
                ]
                : [
                    ".......##.......",
                    "....##.#X#.#....",
                    "...#X#.#X##X#...",
                    "...#X#.#X#XX#.#.",
                    "....#X##X#X#.#X#",
                    ".#..#XXXXXX##X#.",
                    "#X#.#XXXXXXXX#..",
                    "#XX##XXXXXXXX#..",
                    ".#XXXXXXXXXXX#..",
                    "..#XXXXXXXXXX#..",
                    "...#XXXXXXXX#...",
                    "...#XXXXXXXX#...",
                    "....#XXXXXX#....",
                    "....#XXXXXX#....",
                    ".....######.....",
                    "................"
                ];

            const int w = 16, h = 16;
            const int xorBytes = w * h * 4;
            const int andStride = 4; // 16 bits padded to 32-bit DWORD
            const int andBytes = andStride * h;
            const int dibSize = 40 + xorBytes + andBytes;

            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms);

            // ICONDIR (cursor type = 2)
            bw.Write((ushort)0);
            bw.Write((ushort)2);
            bw.Write((ushort)1);

            // ICONDIRENTRY (hotspot at center 8,8)
            bw.Write((byte)w);
            bw.Write((byte)h);
            bw.Write((byte)0);
            bw.Write((byte)0);
            bw.Write((ushort)8); // hotspot X
            bw.Write((ushort)8); // hotspot Y
            bw.Write((uint)dibSize);
            bw.Write((uint)(6 + 16));

            // BITMAPINFOHEADER (height doubled for XOR + AND masks)
            bw.Write((uint)40);
            bw.Write(w);
            bw.Write(h * 2);
            bw.Write((ushort)1);
            bw.Write((ushort)32);
            bw.Write((uint)0);
            bw.Write((uint)(xorBytes + andBytes));
            bw.Write(0);
            bw.Write(0);
            bw.Write((uint)0);
            bw.Write((uint)0);

            // XOR pixels (bottom-up BGRA)
            for (int y = h - 1; y >= 0; y--)
            {
                string row = rows[y];
                for (int x = 0; x < w; x++)
                {
                    char c = row[x];
                    if (c == 'X') { bw.Write((byte)255); bw.Write((byte)255); bw.Write((byte)255); bw.Write((byte)255); }
                    else if (c == '#') { bw.Write((byte)0); bw.Write((byte)0); bw.Write((byte)0); bw.Write((byte)255); }
                    else { bw.Write((byte)0); bw.Write((byte)0); bw.Write((byte)0); bw.Write((byte)0); }
                }
            }

            // AND mask (bottom-up, 1 = transparent, 0 = opaque)
            for (int y = h - 1; y >= 0; y--)
            {
                string row = rows[y];
                ushort mask = 0;
                for (int x = 0; x < w; x++)
                {
                    if (row[x] == '.')
                        mask |= (ushort)(1 << (15 - x));
                }
                bw.Write((byte)(mask >> 8));
                bw.Write((byte)(mask & 0xFF));
                bw.Write((ushort)0);
            }

            ms.Position = 0;
            return new Cursor(ms);
        }
        catch
        {
            return closed ? Cursors.SizeAll : Cursors.Hand;
        }
    }
}
