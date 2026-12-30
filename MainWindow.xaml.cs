using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using REViceEditor.Export;

namespace REViceEditor;

/// <summary>
/// Editor interactions for REVice Editor:
///  - Top-left theme gear toggle preserving all editor state
///  - Video tab with Zoom Out/In, Add Video sample clip append, click/tap timestamp fade,
///    taller rounded-clipped filmstrip, and seamless rounded gray/yellow trim handles
///  - Audio tab with bouncy overshoot volume slider & animated mute/unmute with volume memory
///  - Adjust & Filters with centered smooth-drag RulerSlider and rounded-clipped filter thumbnails
///  - Crop tab with stable-layout presets and sliding overlay outline
///  - Save Video modal pop-up with sliding quality & container selectors and inline filename edit
/// </summary>
public partial class MainWindow : Window
{
    private const double EndpointEpsilon = 0.002;
    private const double MinTrimGapRatio = 0.03;
    private const double HandleWidth = 14.0;
    private const double PlayheadThumbHalf = 9.0;
    private const double SampleDurationSeconds = 84.0;
    private const int WmMouseHWheel = 0x020E;
    private const double MinZoom = 1.0;
    private const double MaxZoom = 3.0;
    private const double ZoomStep = 0.5;


    private int _selectedSegmentIndex;
    private int _activeVisiblePanelIndex;
    private int _transitionVersion;
    private int _selectedAudioChannelIndex;
    private int _selectedSaveQualityIndex;
    private int _clipCount = 1;
    private double _timelineZoom = 1.0;
    private double _trimStartRatio;
    private double _trimEndRatio = 1.0;
    private double _savedVolumeBeforeMute = 100.0;
    private bool _isMuted;
    private bool _isAnimatingMute;
    private bool _isVolumeDragging;
    private double _volumeDragStartX;
    private bool _isDraggingPlayhead;
    private bool _isLoaded;
    private bool _suppressSliderCallback;
    private bool _suppressTimelineScrollSync;
    private bool _suppressPlayheadClamp;
    private bool _isClosingSaveModal;
    private bool _isClosingAddModal;
    private bool _userEditedSaveFileName;
    private HwndSource? _hwndSource;
    private string _saveBaseFileName = "Sample Video";
    private Thumb? _playheadThumb;
    private readonly DispatcherTimer _timestampFadeTimer = new() { Interval = TimeSpan.FromMilliseconds(850) };

    // Public state properties for Codex handoff & automated checks
    public Dictionary<string, double> FilterIntensities { get; } = new();
    public string SelectedAdjust { get; private set; } = "";
    public string SelectedFilter { get; private set; } = FilterLooks.Original;
    public bool IsAudioMuted => _isMuted;
    public double AudioVolume => AudioVolumeSlider.Value;
    public double TimelineZoom => _timelineZoom;
    public int SampleClipCount => _clipCount;
    public string SaveBaseFileName => _saveBaseFileName;
    public string SaveContainer => (_displayedExportPlan?.Settings.Container
        ?? (_clips.Count > 0 ? ExportPlanner.NormalizeContainer(System.IO.Path.GetExtension(_clips[0].OriginalSource.LocalPath)) : null)
        ?? "mp4").ToUpperInvariant();
    public string SaveQualityMode => _selectedSaveQualityIndex == 1 ? "Custom" : "Save in Original Quality";
    public string AudioChannelMode => _selectedAudioChannelIndex switch
    {
        1 => "Stereo",
        2 => "Mono",
        _ => "Same as source"
    };
    public double TrimStartRatio => _selectedClip is { } clip ? clip.TrimStart / clip.Duration : _trimStartRatio;
    public double TrimEndRatio => _selectedClip is { } clip ? clip.TrimEnd / clip.Duration : _trimEndRatio;
    public string SelectedSection => _selectedSegmentIndex switch
    {
        1 => "Audio",
        2 => "Adjust",
        3 => "Filters",
        4 => "Crop",
        _ => "Video"
    };

    public MainWindow()
    {
        InitializeComponent();
        LoadSavedHistory();
        AdjustRulerSlider.DragThreshold = 0;
        AdjustRulerSlider.DragStarted += () => OnVideoRulerDragStarted(filterIntensity: false);
        AdjustRulerSlider.DragPreviewChanged += OnVideoRulerDragPreviewChanged;
        FilterIntensitySlider.DragThreshold = 0;
        FilterIntensitySlider.DragStarted += () => OnVideoRulerDragStarted(filterIntensity: true);
        FilterIntensitySlider.DragPreviewChanged += OnVideoRulerDragPreviewChanged;
        _adjustPreviewTimer.Tick += (_, _) => RefreshAdjustedPreview();
        _playbackTimer.Tick += OnPlaybackTick;
        AdjustResetRequested += (_, _) => ResetAdjustEdits();
        CropResetRequested += (_, _) => ResetTimelineCrops();
        MirrorVideoRequested += (_, _) => ChangeClipOrientation(rotate: false);
        RotateVideoRequested += (_, _) => ChangeClipOrientation(rotate: true);
        BuildAdjustButtons();
        BuildFilterThumbnails();
        BuildCropUI();

        _timestampFadeTimer.Tick += (_, _) =>
        {
            _timestampFadeTimer.Stop();
            if (!_isDraggingPlayhead && !_isPlaying) FadeOutTimestampBubble();
        };
        TimelineHost.LayoutUpdated += (_, _) =>
        {
            AlignTimelineLoadingDots();
            UpdatePlayheadOverlayLine();
            if (PlayheadTimestampBubble.IsVisible)
                PositionTimestampBubble();
        };

        Loaded += OnWindowLoaded;
        SizeChanged += OnLayoutUpdated;
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewMouseRightButtonDown += OnWindowPreviewMouseRightButtonDown;
        PreviewMouseRightButtonUp += OnWindowPreviewMouseRightButtonUp;
        PreviewMouseDown += OnWindowPreviewMouseDownForVolumeEdit;
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;
        _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
        _hwndSource?.AddHook(OnWindowMessage);
        UpdateThemeToggleLabel();
        UpdateTimelineScale();
        UpdateFilmstripClip();
        UpdateSegmentIndicator(animate: false);
        UpdateAudioChannelIndicator(animate: false);
        UpdateHistoryPillLayout(animate: false);
        UpdateHistoryButtons();
        UpdateStatusTextBounds();
        UpdateTrimVisuals();
        UpdateCropOverlay(animate: false);
        if (MainMenuPopupOverlay.Visibility == Visibility.Visible)
            PositionMainMenu();
        if (CancelConfirmOverlay.Visibility == Visibility.Visible)
            PositionCancelConfirmPopup();
        if (OpenConfirmOverlay.Visibility == Visibility.Visible)
            PositionOpenConfirmPopup();
        if (SaveFrameModalOverlay.Visibility == Visibility.Visible)
            UpdateSaveFrameFormatIndicator(animate: false);
        if (AdjustSpeedModalOverlay.Visibility == Visibility.Visible)
            UpdateAdjustSpeedPresetIndicator(animate: false);
        HookPlayheadThumbEvents();
    }

    private static readonly string WindowStateFilePath = System.IO.Path.Combine(AppContext.BaseDirectory, "window-state.txt");
    private WindowState _lastNonMinimizedState = WindowState.Normal;
    private bool _restoringWindowState;
    private bool _restoreMaximizedOnUnminimize;

    public void RestoreSavedWindowState(bool startVisible = false)
    {
        try
        {
            if (!System.IO.File.Exists(WindowStateFilePath)) return;
            string saved = System.IO.File.ReadAllText(WindowStateFilePath).Trim();
            string[] parts = saved.Split('|', 2, StringSplitOptions.TrimEntries);
            if (!Enum.TryParse<WindowState>(parts[0], true, out var target)) return;

            _restoringWindowState = true;
            if (parts.Length == 2 && Enum.TryParse<WindowState>(parts[1], true, out var restore) && restore != WindowState.Minimized)
                _lastNonMinimizedState = restore;
            else if (target != WindowState.Minimized)
                _lastNonMinimizedState = target;

            if (startVisible && target == WindowState.Minimized) target = _lastNonMinimizedState;
            _restoreMaximizedOnUnminimize = target == WindowState.Minimized && _lastNonMinimizedState == WindowState.Maximized;
            WindowState = target;
            _restoringWindowState = false;
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { }
    }

    public void SaveWindowState()
    {
        if (_restoringWindowState) return;
        try
        {
            if (WindowState != WindowState.Minimized) _lastNonMinimizedState = WindowState;
            string content = WindowState == WindowState.Minimized
                ? $"{WindowState.Minimized}|{_lastNonMinimizedState}"
                : WindowState.ToString();
            System.IO.File.WriteAllText(WindowStateFilePath, content);
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException) { }
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (_isLoaded && !_restoringWindowState)
        {
            if (_restoreMaximizedOnUnminimize && WindowState == WindowState.Normal)
            {
                _restoreMaximizedOnUnminimize = false;
                _restoringWindowState = true;
                WindowState = WindowState.Maximized;
                _restoringWindowState = false;
            }
            else if (WindowState != WindowState.Minimized)
            {
                _restoreMaximizedOnUnminimize = false;
            }
            SaveWindowState();
            if (WindowState != WindowState.Minimized)
                Dispatcher.BeginInvoke(AlignTimelineLoadingDots, DispatcherPriority.Loaded);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        SaveWindowState();
        _frameCaptureJob?.Cancel();
        _frameCaptureJob = null;
        _timestampFadeTimer.Stop();
        CancelExportInspection();
        ClosePreviewPlayback();
        _hwndSource?.RemoveHook(OnWindowMessage);
        base.OnClosed(e);
    }

    /// <summary>Supports Windows two-finger touchpad horizontal swipes (WM_MOUSEHWHEEL) over the zoomed timeline.</summary>
    private IntPtr OnWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int settingChange = 0x001A;
        if (msg == settingChange && Application.Current is App app)
            Dispatcher.BeginInvoke(app.RefreshSystemAppearance);

        if (msg == WmMouseHWheel && TimelineScrollViewer.ScrollableWidth > 0 && TimelineScrollViewer.IsMouseOver)
        {
            short tilt = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
            double next = Math.Clamp(TimelineScrollViewer.HorizontalOffset + (tilt * 0.55), 0, TimelineScrollViewer.ScrollableWidth);
            TimelineScrollViewer.ScrollToHorizontalOffset(next);
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void OnTimelinePreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (TimelineScrollViewer.ScrollableWidth <= 0) return;
        double delta = -e.Delta * 0.6;
        double next = Math.Clamp(TimelineScrollViewer.HorizontalOffset + delta, 0, TimelineScrollViewer.ScrollableWidth);
        TimelineScrollViewer.ScrollToHorizontalOffset(next);
        e.Handled = true;
    }

    private void OnLayoutUpdated(object sender, SizeChangedEventArgs e)
    {
        if (!_isLoaded) return;
        if (WindowState != WindowState.Minimized) _lastNonMinimizedState = WindowState;
        UpdateTimelineScale();
        UpdateFilmstripClip();
        UpdateSegmentIndicator(animate: false);
        UpdateAudioChannelIndicator(animate: false);
        UpdateHistoryPillLayout(animate: false);
        UpdateStatusTextBounds();
        UpdateTrimVisuals();
        UpdateCropOverlay(animate: false);
        if (MainMenuPopupOverlay.Visibility == Visibility.Visible)
            PositionMainMenu();
        if (CancelConfirmOverlay.Visibility == Visibility.Visible)
            PositionCancelConfirmPopup();
        if (OpenConfirmOverlay.Visibility == Visibility.Visible)
            PositionOpenConfirmPopup();
        if (SaveFrameModalOverlay.Visibility == Visibility.Visible)
            UpdateSaveFrameFormatIndicator(animate: false);
        if (AdjustSpeedModalOverlay.Visibility == Visibility.Visible)
            UpdateAdjustSpeedPresetIndicator(animate: false);
        if (SaveVideoModalOverlay.Visibility == Visibility.Visible)
            UpdateSaveQualityIndicator(animate: false);
        if (_isDraggingPlayhead)
        {
            UpdateTimestampBubblePositionAndText();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
        bool redo = e.Key == Key.Y || (e.Key == Key.Z && shift);
        if (ctrl && !alt && (redo || e.Key == Key.Z))
        {
            if (ExportProgressModalOverlay.IsVisible || CustomValueModalOverlay.IsVisible || IsAdjustSpeedModalOpen || SaveFrameModalOverlay.IsVisible || CustomCropModalOverlay.IsVisible || SaveVideoModalOverlay.IsVisible || AddVideoModalOverlay.IsVisible)
                return;
            if (Keyboard.FocusedElement is TextBoxBase or PasswordBox)
                return;

            if (redo)
                Redo();
            else
                Undo();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (ExportProgressModalOverlay.IsVisible || CustomValueModalOverlay.IsVisible || IsAdjustSpeedModalOpen || SaveFrameModalOverlay.IsVisible || CustomCropModalOverlay.IsVisible || SaveVideoModalOverlay.IsVisible || AddVideoModalOverlay.IsVisible)
            {
                // Keep Space from toggling playback behind modal overlays.
                var topModal = ExportProgressModalOverlay.IsVisible ? ExportProgressModalOverlay
                    : CustomValueModalOverlay.IsVisible ? CustomValueModalOverlay
                    : IsAdjustSpeedModalOpen ? AdjustSpeedModalOverlay : SaveFrameModalOverlay.IsVisible ? SaveFrameModalOverlay
                    : CustomCropModalOverlay.IsVisible ? CustomCropModalOverlay
                    : SaveVideoModalOverlay.IsVisible ? SaveVideoModalOverlay : AddVideoModalOverlay;
                if (!topModal.IsKeyboardFocusWithin)
                    e.Handled = true;
                return;
            }

            if (Keyboard.FocusedElement is TextBoxBase or PasswordBox)
                return;

            if (IsImageMode) return;

            if (e.Key == Key.Space)
            {
                e.Handled = true;
                if (!e.IsRepeat)
                    TogglePlayback();
                return;
            }
        }

        if ((e.Key is Key.OemComma or Key.OemPeriod) && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (ExportProgressModalOverlay.IsVisible || CustomValueModalOverlay.IsVisible || IsAdjustSpeedModalOpen ||
                SaveFrameModalOverlay.IsVisible || CustomCropModalOverlay.IsVisible || SaveVideoModalOverlay.IsVisible ||
                AddVideoModalOverlay.IsVisible || CancelConfirmOverlay.IsVisible || OpenConfirmOverlay.IsVisible ||
                ContextMenuOverlay.IsVisible || MainMenuPopupOverlay.IsVisible)
            {
                return;
            }
            if (Keyboard.FocusedElement is TextBoxBase or PasswordBox)
                return;
            if (_clips.Count == 0)
                return;

            e.Handled = true;
            StepFrame(e.Key == Key.OemComma ? -1 : 1);
            return;
        }

        if ((e.Key is Key.Left or Key.Right) && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (_activeVisiblePanelIndex != 0 || _clips.Count == 0 || _selectedClip == null)
                return;
            if (ExportProgressModalOverlay.IsVisible || CustomValueModalOverlay.IsVisible || IsAdjustSpeedModalOpen ||
                SaveFrameModalOverlay.IsVisible || CustomCropModalOverlay.IsVisible || SaveVideoModalOverlay.IsVisible ||
                AddVideoModalOverlay.IsVisible || CancelConfirmOverlay.IsVisible || OpenConfirmOverlay.IsVisible ||
                ContextMenuOverlay.IsVisible || MainMenuPopupOverlay.IsVisible)
            {
                return;
            }
            if (Keyboard.FocusedElement is TextBoxBase or PasswordBox)
                return;

            e.Handled = true;
            SelectAdjacentClip(e.Key == Key.Left ? -1 : 1);
            return;
        }

        // Preview zoom shortcuts: '=' zoom in, '-' zoom out (Ctrl = exact 1% step), '0' reset zoom & pan to fit
        if (!alt && HasPreviewMedia && !IsEmptyMode &&
            !IsAnyOverlayOpenForPreviewZoom() &&
            Keyboard.FocusedElement is not (TextBoxBase or PasswordBox))
        {
            if (e.Key is Key.OemPlus or Key.Add)
            {
                e.Handled = true;
                StepPreviewZoom(zoomIn: true, fineStep: ctrl);
                return;
            }
            if (e.Key is Key.OemMinus or Key.Subtract)
            {
                e.Handled = true;
                StepPreviewZoom(zoomIn: false, fineStep: ctrl);
                return;
            }
            if (!ctrl && (e.Key is Key.D0 or Key.NumPad0) && Keyboard.Modifiers == ModifierKeys.None &&
                FindAncestor<Controls.RulerSlider>(Keyboard.FocusedElement as DependencyObject) == null)
            {
                e.Handled = true;
                ResetPreviewZoom(showFeedback: true);
                return;
            }
        }

        if (e.Key == Key.Escape)
        {
            // While exporting, Esc MUST NOT dismiss the progress pop-up or cancel anything.
            if (ExportProgressModalOverlay.Visibility == Visibility.Visible)
            {
                e.Handled = true;
                return;
            }
            if (ContextMenuOverlay.Visibility == Visibility.Visible)
            {
                CloseContextMenu(animate: true);
                e.Handled = true;
                return;
            }
            if (CustomValueModalOverlay.Visibility == Visibility.Visible)
            {
                CloseCustomValueModal(animate: true);
                e.Handled = true;
                return;
            }
            // Dismiss the topmost active pop-up (Save Frame -> Adjust Speed -> Custom Crop -> Save Video -> Add Video -> Main Menu) and consume Esc so main Cancel never runs.
            if (SaveFrameModalOverlay.Visibility == Visibility.Visible)
            {
                CloseSaveFrameModal(animate: true);
                e.Handled = true;
                return;
            }
            if (AdjustSpeedModalOverlay.Visibility == Visibility.Visible)
            {
                if (AdjustSpeedValueEditHost.Visibility == Visibility.Visible)
                    CancelAdjustSpeedValueEdit();
                else
                    CloseAdjustSpeedModal(animate: true, canceled: true);
                e.Handled = true;
                return;
            }
            if (CustomCropModalOverlay.Visibility == Visibility.Visible)
            {
                CloseCustomCropModal(animate: true, canceled: true);
                e.Handled = true;
                return;
            }
            if (SaveVideoModalOverlay.Visibility == Visibility.Visible)
            {
                CloseSaveModal();
                e.Handled = true;
                return;
            }
            if (AddVideoModalOverlay.Visibility == Visibility.Visible)
            {
                CloseAddVideoModal();
                e.Handled = true;
                return;
            }
            if (CancelConfirmOverlay.Visibility == Visibility.Visible)
            {
                CloseCancelConfirmPopup();
                e.Handled = true;
                return;
            }
            if (OpenConfirmOverlay.Visibility == Visibility.Visible)
            {
                CloseOpenConfirmPopup();
                e.Handled = true;
                return;
            }
            if (MainMenuPopupOverlay.Visibility == Visibility.Visible)
            {
                if (_isHistorySubmenuOpen) SetHistorySubmenuOpen(false, animate: true);
                else if (_isAppearanceSubmenuOpen) SetAppearanceSubmenuOpen(false, animate: true);
                else CloseMainMenu(animate: true);
                e.Handled = true;
                return;
            }
            if (IsInitialVideoLoading)
            {
                ClearTimeline();
                e.Handled = true;
                return;
            }
            if (_photoOpenJob != null || IsImageMode && IsVideoLoading)
            {
                CancelCandidate();
                SetPreviewStatus("");
                e.Handled = true;
                return;
            }
            if (_cropDragThumb != null)
            {
                CancelCropGestures();
                e.Handled = true;
                return;
            }
            if (_trimDragHandle is { } handle)
            {
                handle.CancelDrag();
                e.Handled = true;
                return;
            }
            if (_isDraggingPlayhead)
            {
                if (_stripScrub) CancelStripScrub();
                else _playheadThumb?.CancelDrag();
                e.Handled = true;
            }
        }
    }

    private void OnEmptyStateClick(object sender, MouseButtonEventArgs e)
    {
        if (IsVideoLoading || EmptyStateLayer.Visibility != Visibility.Visible) return;
        ChooseVideo(false);
        e.Handled = true;
    }

    private void OnEmptyStateKeyDown(object sender, KeyEventArgs e)
    {
        if (IsVideoLoading || EmptyStateLayer.Visibility != Visibility.Visible) return;
        if (e.Key is Key.Enter or Key.Space)
        {
            ChooseVideo(false);
            e.Handled = true;
        }
    }

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        e.Effects = GetDroppedFile(e, out _) != null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnWindowDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        string? path = GetDroppedFile(e, out bool isAdd);
        if (path == null) return;
        if (isAdd)
        {
            CloseAddVideoModal(animate: false);
            RequestOpen(path, append: true);
        }
        else if (_clips.Count > 0 || IsImageMode)
            ShowOpenConfirmPopup(path);
        else
            RequestOpen(path, append: false);
    }

    private string? GetDroppedFile(DragEventArgs e, out bool isAdd)
    {
        isAdd = AddVideoModalOverlay.IsVisible;
        if (IsVideoLoading || SaveVideoModalOverlay.IsVisible || SaveFrameModalOverlay.IsVisible ||
            OpenConfirmOverlay.IsVisible || CancelConfirmOverlay.IsVisible || ExportProgressModalOverlay.IsVisible ||
            CustomCropModalOverlay.IsVisible || CustomValueModalOverlay.IsVisible || IsAdjustSpeedModalOpen ||
            !e.Data.GetDataPresent(DataFormats.FileDrop) ||
            e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files)
            return null;

        bool firstIsVideo = SupportedVideoExtensions.Contains(System.IO.Path.GetExtension(files[0]), StringComparer.OrdinalIgnoreCase);
        if (isAdd) return firstIsVideo ? files[0] : null;
        if (EmptyStateLayer.IsVisible) return files.Length == 1 || firstIsVideo ? files[0] : null;
        return files.Length == 1 && IsInsideElement(e.OriginalSource as DependencyObject, PreviewStage) ? files[0] : null;
    }

    public void OpenAddVideoModal()
    {
        if (IsVideoLoading || _clips.Count == 0 || SaveVideoModalOverlay.Visibility == Visibility.Visible) return;
        if (_isPlaying) SetPreviewPlaying(false);
        _isClosingAddModal = false;
        AddVideoModalOverlay.BeginAnimation(OpacityProperty, null);
        AddVideoModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        AddVideoModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        AddVideoModalOverlay.Opacity = 0.0;
        AddVideoModalCardScale.ScaleX = 0.94;
        AddVideoModalCardScale.ScaleY = 0.94;
        AddVideoModalOverlay.Visibility = Visibility.Visible;
        AddVideoModalCard.Focus();

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        AddVideoModalOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        AddVideoModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        AddVideoModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    public void CloseAddVideoModal(bool animate = true)
    {
        if (_isClosingAddModal || AddVideoModalOverlay.Visibility != Visibility.Visible) return;
        if (!animate)
        {
            AddVideoModalOverlay.BeginAnimation(OpacityProperty, null);
            AddVideoModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            AddVideoModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            AddVideoModalOverlay.Visibility = Visibility.Collapsed;
            AddVideoModalOverlay.Opacity = 1.0;
            AddVideoModalCardScale.ScaleX = 1.0;
            AddVideoModalCardScale.ScaleY = 1.0;
            return;
        }

        _isClosingAddModal = true;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fadeOut = new DoubleAnimation(AddVideoModalOverlay.Opacity, 0.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
        fadeOut.Completed += (_, _) =>
        {
            _isClosingAddModal = false;
            AddVideoModalOverlay.Visibility = Visibility.Collapsed;
            AddVideoModalOverlay.BeginAnimation(OpacityProperty, null);
            AddVideoModalOverlay.Opacity = 1.0;
            AddVideoModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            AddVideoModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            AddVideoModalCardScale.ScaleX = 1.0;
            AddVideoModalCardScale.ScaleY = 1.0;
        };
        AddVideoModalOverlay.BeginAnimation(OpacityProperty, fadeOut);
        AddVideoModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        AddVideoModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
    }

    private void OnAddVideoCloseClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        CloseAddVideoModal(animate: true);
    }

    private void OnAddVideoModalBackdropClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseAddVideoModal(animate: true);
    }

    private void OnAddVideoModalCardClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ChooseVideo(append: true);
    }

    private void OnAddVideoModalKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space)
        {
            e.Handled = true;
            ChooseVideo(append: true);
        }
    }

    // -------------------------------------------------------------------
    // Temporary Theme Toggle (Gear immediately right of Open video)
    // -------------------------------------------------------------------
    private void OnThemeToggleClick(object sender, RoutedEventArgs e)
    {
        if (Application.Current is not App app) return;
        app.ApplySystemTheme(!app.IsLightThemeActive);
        UpdateThemeToggleLabel();
    }

    public void UpdateThemeToggleLabel()
    {
        AutomationProperties.SetName(ThemeToggleButton, "More options");
        ThemeToggleButton.ToolTip = "More options";
    }

    private static readonly DependencyPropertyKey HasTimelineClipsPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(HasTimelineClips), typeof(bool), typeof(MainWindow),
            new PropertyMetadata(false));

    public static readonly DependencyProperty HasTimelineClipsProperty = HasTimelineClipsPropertyKey.DependencyProperty;

    public bool HasTimelineClips => (bool)GetValue(HasTimelineClipsProperty);

    public void ApplyStaticPreviewState(bool isEmpty)
    {
        bool showSample = !isEmpty && _clips.Count == 0;
        bool showClip = !isEmpty && _clips.Count > 0;
        if (showSample)
        {
            SamplePreviewImage.Source ??= new BitmapImage(new Uri("pack://application:,,,/REViceEditor;component/Assets/Samples/sample-frame.png"));
            if (FilmstripThumbnails.Children.Count == 0)
                AddSampleThumbnails();
        }
        SamplePreviewImage.Visibility = showSample ? Visibility.Visible : Visibility.Collapsed;
        SetFilterSampleTiles(showSample);
        FilmstripThumbnails.Visibility = showSample ? Visibility.Visible : Visibility.Collapsed;
        ClipPlaceholderTrack.Visibility = showClip ? Visibility.Visible : Visibility.Collapsed;
        ClipThumbnails.Visibility = showClip ? Visibility.Visible : Visibility.Collapsed;

        PopulatedPreviewLayer.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
        PopulatedTimelineLayer.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
        TrimHandlesCanvas.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
        PlayheadSlider.IsEnabled = showClip;
        PlayheadSlider.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;

        EmptyStateLayer.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        EmptyTimelineLayer.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;

        PlayPauseButton.IsEnabled = showClip && !_adjustDragActive;
        CancelButton.IsEnabled = showClip;
        DoneButton.IsEnabled = showClip;
        ZoomInButton.IsEnabled = showClip;
        ZoomOutButton.IsEnabled = showClip;
        SpeedToggleButton.IsEnabled = showClip;
        if (!showClip) CloseAdjustSpeedModal(animate: false);
        AddVideoButton.IsEnabled = showClip && !IsVideoLoading;
        TabAudio.IsEnabled = TabAdjust.IsEnabled = TabFilters.IsEnabled = TabCrop.IsEnabled = showClip;
        UpdateClipSelection();
        if (!showClip) SelectVideoForEmptyTimeline();
        SetValue(HasTimelineClipsPropertyKey, showClip);
        UpdateVideoLoadingLock();
        UpdateHistoryPill(showClip, animate: _isLoaded);

        SetEditorMode(isEmpty ? EditorMode.Empty : EditorMode.Video);

        HideTimestampBubbleImmediate();
    }

    // -------------------------------------------------------------------
    // Video Timeline Zoom, Add Sample Clip & True Rounded Clipping
    // -------------------------------------------------------------------
    private void OnZoomOutClick(object sender, RoutedEventArgs e)
    {
        if (HasTimelineClips) SetTimelineZoom(_timelineZoom - ZoomStep);
    }

    private void OnZoomInClick(object sender, RoutedEventArgs e)
    {
        if (HasTimelineClips) SetTimelineZoom(_timelineZoom + ZoomStep);
    }

    public void SetTimelineZoom(double zoom)
    {
        double clampedZoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        bool isReturningToFit = clampedZoom <= MinZoom + 0.001;
        _timelineZoom = clampedZoom;

        UpdateTimelineScale();
        TimelineScrollViewer.UpdateLayout();

        if (isReturningToFit && _clipCount == 1)
        {
            TimelineScrollViewer.ScrollToHorizontalOffset(0);
        }
        else
        {
            double maxOffset = Math.Max(0, TimelineScrollViewer.ScrollableWidth);
            if (TimelineScrollViewer.HorizontalOffset > maxOffset)
            {
                TimelineScrollViewer.ScrollToHorizontalOffset(maxOffset);
            }
        }

        UpdateFilmstripClip();
        UpdateTrimVisuals();
        SyncExternalScrollBar();
    }

    public void AppendSampleClip()
    {
        if (FilmstripThumbnails.Children.Count == 0)
            AddSampleThumbnails();
        _clipCount++;
        FilmstripThumbnails.Columns = _clipCount * 8;
        AddSampleThumbnails();
        UpdateTimelineScale();
        TimelineScrollViewer.UpdateLayout();
        UpdateFilmstripClip();
        UpdateTrimVisuals();
        SyncExternalScrollBar();
    }

    private void AddSampleThumbnails()
    {
        for (int i = 1; i <= 8; i++)
        {
            var src = new BitmapImage(new Uri($"pack://application:,,,/REViceEditor;component/Assets/Samples/thumb-{i:D2}.png"));
            FilmstripThumbnails.Children.Add(new Border
            {
                Background = new ImageBrush(src)
                {
                    Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center
                }
            });
        }
    }

    private void OnTimelineViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateTimelineScale();
        UpdateFilmstripClip();
        UpdateTrimVisuals();
        SyncExternalScrollBar();
    }

    private void OnTimelineScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        SyncExternalScrollBar();
        QueueVisibleThumbnails();
        UpdateTrimTimestamp();
    }

    private void OnExternalTimelineScrollValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressTimelineScrollSync) return;
        TimelineScrollViewer.ScrollToHorizontalOffset(e.NewValue);
    }

    private void SyncExternalScrollBar()
    {
        if (TimelineHorizontalScrollBar == null) return;
        _suppressTimelineScrollSync = true;
        TimelineHorizontalScrollBar.Maximum = Math.Max(0, TimelineScrollViewer.ScrollableWidth);
        TimelineHorizontalScrollBar.ViewportSize = Math.Max(1, TimelineScrollViewer.ViewportWidth);
        TimelineHorizontalScrollBar.Value = Math.Clamp(TimelineScrollViewer.HorizontalOffset, 0, Math.Max(0, TimelineScrollViewer.ScrollableWidth));
        _suppressTimelineScrollSync = false;
    }

    private double GetTimelineWidth()
    {
        if (!double.IsNaN(TimelineHost.Width) && TimelineHost.Width > 0)
            return TimelineHost.Width;
        return TimelineHost.ActualWidth;
    }

    public void UpdateTimelineScale()
    {
        double viewportW = TimelineScrollViewer.ActualWidth;
        if (viewportW <= 0) return;

        double scale = _timelineZoom * Math.Max(1.0, 1.0 + (_clipCount - 1) * 0.45);
        double targetWidth = Math.Max(viewportW, viewportW * scale);
        TimelineHost.Width = targetWidth;
        FilmstripWell.Width = targetWidth;
        TrimHandlesCanvas.Width = targetWidth;
    }

    public void UpdateFilmstripClip()
    {
        double w = GetTimelineWidth();
        double h = FilmstripWell.ActualHeight > 0 ? FilmstripWell.ActualHeight : FilmstripWell.Height;
        if (w <= 0 || h <= 0) return;
        FilmstripWell.Clip = new RectangleGeometry(new Rect(0, 0, w, h), ClipCornerRadius, ClipCornerRadius);
    }

    // -------------------------------------------------------------------
    // Main Menu Fade Transitions
    // -------------------------------------------------------------------
    private FrameworkElement GetPanelByIndex(int index) => index switch
    {
        1 => AudioToolPanel,
        2 => AdjustToolPanel,
        3 => FiltersToolPanel,
        4 => CropToolPanel,
        _ => VideoToolPanel
    };

    private void OnSegmentChecked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tagStr || !int.TryParse(tagStr, out int index))
            return;

        if (IsImageMode)
        {
            if (index is not (2 or 3 or 4))
            {
                TabAdjust.IsChecked = true;
                return;
            }
        }
        else if (index != 0 && _clips.Count == 0)
        {
            SelectVideoForEmptyTimeline();
            return;
        }

        _selectedSegmentIndex = index;
        if (!_isLoaded)
        {
            SetActivePanelImmediate(index);
            return;
        }

        UpdateSegmentIndicator(animate: true);
        TransitionToPanel(index);
    }

    public void SetActivePanelImmediate(int targetIndex)
    {
        if (IsImageMode)
        {
            if (targetIndex is not (2 or 3 or 4))
                targetIndex = 2;
        }
        else if (targetIndex != 0 && _clips.Count == 0)
        {
            SelectVideoForEmptyTimeline();
            return;
        }
        bool filtersToggled = (targetIndex == 3) != (_activeVisiblePanelIndex == 3);
        bool cropToggled = (targetIndex == 4) != (_activeVisiblePanelIndex == 4);
        _transitionVersion++;
        _activeVisiblePanelIndex = targetIndex;
        for (int i = 0; i < 5; i++)
        {
            var panel = GetPanelByIndex(i);
            panel.BeginAnimation(OpacityProperty, null);
            bool isTarget = i == targetIndex;
            panel.Visibility = isTarget ? Visibility.Visible : Visibility.Collapsed;
            panel.Opacity = isTarget ? 1.0 : 0.0;
            panel.IsHitTestVisible = isTarget;
        }
        if (targetIndex == 0) { UpdateTimelineScale(); UpdateFilmstripClip(); UpdateTrimVisuals(); }
        if (targetIndex == 1) UpdateAudioChannelIndicator(animate: false);
        UpdatePreviewCropOverlayVisibility();
        if (cropToggled) OnCropPanelChanged(targetIndex == 4);
        RefreshAdjustedPreview();
        if (filtersToggled) OnFiltersPanelVisibilityChanged();
    }

    private void SelectVideoForEmptyTimeline()
    {
        TabVideo.IsChecked = true;
        _selectedSegmentIndex = 0;
        SetActivePanelImmediate(0);
        UpdateSegmentIndicator(animate: false);
    }

    private void TransitionToPanel(int targetIndex)
    {
        if (targetIndex == _activeVisiblePanelIndex) return;

        int version = ++_transitionVersion;
        var outgoing = GetPanelByIndex(_activeVisiblePanelIndex);
        var incoming = GetPanelByIndex(targetIndex);

        for (int i = 0; i < 5; i++)
        {
            var p = GetPanelByIndex(i);
            p.BeginAnimation(OpacityProperty, null);
            if (p != outgoing && p != incoming)
            {
                p.Visibility = Visibility.Collapsed;
                p.Opacity = 0.0;
            }
            p.IsHitTestVisible = false;
        }

        var fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(95))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (version != _transitionVersion) return;

            bool filtersToggled = (targetIndex == 3) != (_activeVisiblePanelIndex == 3);
            bool cropToggled = (targetIndex == 4) != (_activeVisiblePanelIndex == 4);
            outgoing.Visibility = Visibility.Collapsed;
            outgoing.Opacity = 0.0;
            _activeVisiblePanelIndex = targetIndex;

            incoming.Opacity = 0.0;
            incoming.Visibility = Visibility.Visible;
            incoming.IsHitTestVisible = true;

            if (targetIndex == 0) Dispatcher.BeginInvoke(() => { UpdateTimelineScale(); UpdateFilmstripClip(); UpdateTrimVisuals(); });
            if (targetIndex == 1) Dispatcher.BeginInvoke(() => UpdateAudioChannelIndicator(animate: false));
            UpdatePreviewCropOverlayVisibility();
            if (cropToggled) OnCropPanelChanged(targetIndex == 4);
            RefreshAdjustedPreview();
            if (filtersToggled) OnFiltersPanelVisibilityChanged();

            incoming.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(155))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        };

        outgoing.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void OnSegmentedMenuGridSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_isLoaded)
            UpdateSegmentIndicator(animate: false);
    }

    public void UpdateSegmentIndicator(bool animate)
    {
        double totalWidth = SegmentedMenuGrid.ActualWidth;
        if (totalWidth <= 0) return;

        var (slotIndex, totalSlots) = GetSegmentIndicatorPosition();
        double segmentWidth = totalWidth / totalSlots;
        double targetX = slotIndex * segmentWidth;
        SegmentSelectionIndicator.Width = segmentWidth;

        if (!animate)
        {
            SegmentIndicatorTransform.BeginAnimation(TranslateTransform.XProperty, null);
            SegmentIndicatorTransform.X = targetX;
            return;
        }

        SegmentIndicatorTransform.BeginAnimation(
            TranslateTransform.XProperty,
            new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(210))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    // -------------------------------------------------------------------
    // Audio Tab — Elastic overshoot drag + Animated Mute/Unmute with memory
    // -------------------------------------------------------------------
    private void OnVolumeSliderMouseDown(object sender, MouseButtonEventArgs e)
    {
        _isVolumeDragging = true;
        _volumeDragStartX = e.GetPosition(AudioVolumeSliderHost).X;
        _volumeDragPendingSnapshot = CaptureSnapshot();
    }

    private void OnVolumeSliderMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isVolumeDragging || e.LeftButton != MouseButtonState.Pressed) return;

        double x = e.GetPosition(AudioVolumeSliderHost).X;
        double w = AudioVolumeSliderHost.ActualWidth;
        if (w <= 0) return;

        // Slight visual overshoot stretch when pulled past 0% or 100%; actual Value stays clamped [0..100]
        double overshoot = 0;
        if (x < 0) overshoot = Math.Max(-14, x * 0.25);
        else if (x > w) overshoot = Math.Min(14, (x - w) * 0.25);

        VolumeOvershootTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        VolumeStretchScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        VolumeOvershootTranslate.X = overshoot;
        VolumeStretchScale.ScaleX = 1.0 + Math.Abs(overshoot) / Math.Max(200.0, w);
    }

    private void OnVolumeSliderMouseUp(object sender, MouseButtonEventArgs e) => ReleaseVolumeOvershoot();
    private void OnVolumeSliderLostCapture(object sender, MouseEventArgs e) => ReleaseVolumeOvershoot();

    private void ReleaseVolumeOvershoot()
    {
        if (!_isVolumeDragging) return;
        _isVolumeDragging = false;

        if (_volumeDragPendingSnapshot is { } before)
        {
            _volumeDragPendingSnapshot = null;
            if (!SnapshotsEqual(before, CaptureSnapshot()))
                PushUndoSnapshot(before);
        }

        if (Math.Abs(VolumeOvershootTranslate.X) > 0.1 || Math.Abs(VolumeStretchScale.ScaleX - 1.0) > 0.001)
        {
            var bounce = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 };
            VolumeOvershootTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = bounce });
            VolumeStretchScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = bounce });
        }
    }

    private void OnAudioMuteClick(object sender, RoutedEventArgs e) => SetMuted(!_isMuted, animate: true);

    public void SetMuted(bool muted, bool animate)
    {
        if (_isMuted == muted) return;
        RecordCurrentStateForUndo();

        // Capture settled volume BEFORE starting mute animation so intermediate values never overwrite it
        if (muted && AudioVolumeSlider.Value > 0.0)
        {
            _savedVolumeBeforeMute = AudioVolumeSlider.Value;
        }

        _isMuted = muted;
        AudioMuteButton.IsChecked = muted;
        UpdateMuteAccessibilityAndIcon(muted, animate);
        UpdatePreviewAudioVolume();

        double targetVol = muted ? 0.0 : (_savedVolumeBeforeMute > 0.0 ? _savedVolumeBeforeMute : 100.0);

        if (!animate)
        {
            _isAnimatingMute = true;
            AudioVolumeSlider.BeginAnimation(RangeBase.ValueProperty, null);
            AudioVolumeSlider.Value = targetVol;
            _isAnimatingMute = false;
            return;
        }

        _isAnimatingMute = true;
        var anim = new DoubleAnimation(targetVol, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 }
        };
        anim.Completed += (_, _) =>
        {
            AudioVolumeSlider.BeginAnimation(RangeBase.ValueProperty, null);
            AudioVolumeSlider.Value = Math.Clamp(targetVol, 0.0, 100.0);
            _isAnimatingMute = false;
        };
        AudioVolumeSlider.BeginAnimation(RangeBase.ValueProperty, anim);
    }

    private void UpdateMuteAccessibilityAndIcon(bool muted, bool animate)
    {
        string actionLabel = muted ? "Unmute audio" : "Mute audio";
        AutomationProperties.SetName(AudioMuteButton, actionLabel);
        AudioMuteButton.ToolTip = actionLabel;

        double unmutedTarget = muted ? 0.0 : 1.0;
        double mutedTarget = muted ? 1.0 : 0.0;
        if (animate)
        {
            var dur = TimeSpan.FromMilliseconds(160);
            SpeakerUnmutedIcon.BeginAnimation(OpacityProperty, new DoubleAnimation(unmutedTarget, dur));
            SpeakerMutedIcon.BeginAnimation(OpacityProperty, new DoubleAnimation(mutedTarget, dur));
        }
        else
        {
            SpeakerUnmutedIcon.BeginAnimation(OpacityProperty, null);
            SpeakerMutedIcon.BeginAnimation(OpacityProperty, null);
            SpeakerUnmutedIcon.Opacity = unmutedTarget;
            SpeakerMutedIcon.Opacity = mutedTarget;
        }
    }

    private void OnAudioVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        double clamped = Math.Clamp(e.NewValue, 0.0, 100.0);
        if (AudioVolumeText != null)
        {
            AudioVolumeText.Text = $"{Math.Round(clamped):0}%";
        }
        if (_isAnimatingMute || _restoringHistory)
        {
            UpdatePreviewAudioVolume();
            return;
        }

        if (_isLoaded && !_isVolumeDragging && Math.Abs(e.NewValue - e.OldValue) > 0.001)
        {
            var before = CaptureSnapshot() with { AudioVolume = Math.Clamp(e.OldValue, 0.0, 100.0) };
            PushUndoSnapshot(before);
        }

        if (clamped <= 0.001 && !_isMuted)
        {
            _isMuted = true;
            AudioMuteButton.IsChecked = true;
            UpdateMuteAccessibilityAndIcon(muted: true, animate: true);
        }
        else if (clamped > 0.001)
        {
            _savedVolumeBeforeMute = clamped;
            if (_isMuted)
            {
                _isMuted = false;
                AudioMuteButton.IsChecked = false;
                UpdateMuteAccessibilityAndIcon(muted: false, animate: true);
            }
        }
        UpdatePreviewAudioVolume();
    }

    private void OnAudioChannelChecked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tagStr || !int.TryParse(tagStr, out int index))
            return;
        if (_isLoaded && !_restoringHistory && _selectedAudioChannelIndex != index)
            RecordCurrentStateForUndo();
        _selectedAudioChannelIndex = index;
        if (_isLoaded)
        {
            UpdateAudioChannelIndicator(animate: !_restoringHistory);
            if (!_restoringHistory) ApplyPreviewAudioChannelMode();
        }
    }

    public void UpdateAudioChannelIndicator(bool animate) =>
        SlideIndicator(AudioChannelGrid, AudioChannelIndicator, AudioChannelIndicatorTransform, _selectedAudioChannelIndex, 3, animate);

    // -------------------------------------------------------------------
    // Adjust Panel
    // -------------------------------------------------------------------
    /// <summary>Command and event hooks for the Adjust tab Reset button.</summary>
    public ICommand? ResetAdjustCommand { get; set; }
    public event EventHandler? AdjustResetRequested;

    private void BuildAdjustButtons()
    {
        AdjustButtonsRow.Children.Clear();
        for (int i = 0; i < AdjustmentFilters.Names.Length; i++)
        {
            string name = AdjustmentFilters.Names[i];

            var btn = new RadioButton
            {
                GroupName = "AdjustTool",
                Style = (Style)FindResource("RadioButton.AdjustCircle"),
                Margin = new Thickness(i == 0 ? 0 : 12, 0, 0, 0),
                Tag = name,
                ToolTip = name,
                IsChecked = false,
                Content = CreateAdjustGlyph(name)
            };
            AutomationProperties.SetName(btn, name);
            btn.Checked += OnAdjustButtonChecked;
            AdjustButtonsRow.Children.Add(btn);
        }

        // Decorative divider matching Crop + Reset action button
        AdjustButtonsRow.Children.Add(CreateCropGroupDivider(leftMargin: 12, rightMargin: 12));

        var resetBtn = new Button
        {
            Name = "AdjustResetButton",
            Style = (Style)FindResource("Button.AdjustCircleAction"),
            ToolTip = "Reset",
            Tag = "Reset",
            Content = CreateResetIcon()
        };
        AutomationProperties.SetName(resetBtn, "Reset adjustments");
        resetBtn.Click += (_, _) =>
        {
            if (ResetAdjustCommand?.CanExecute(null) == true)
                ResetAdjustCommand.Execute(null);
            AdjustResetRequested?.Invoke(this, EventArgs.Empty);
        };
        AdjustButtonsRow.Children.Add(resetBtn);
    }

    private static UIElement CreateAdjustGlyph(string name)
    {
        if (CreateCustomAdjustGlyph(name) is { } custom)
            return custom;

        if (name == "EXPOSURE")
        {
            return new TextBlock
            {
                Text = "±",
                FontSize = 22,
                FontWeight = FontWeights.Medium,
                Margin = new Thickness(0, -2, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        if (name == "BLACK POINT")
        {
            var innerCircle = new Ellipse
            {
                Width = 16,
                Height = 16,
                StrokeThickness = 1.5,
                Fill = Brushes.White
            };
            innerCircle.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(
                    System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
            });
            var blackDot = new Ellipse
            {
                Width = 6.5,
                Height = 6.5,
                Fill = Brushes.Black
            };
            var g = new Grid { Width = 20, Height = 20 };
            g.Children.Add(innerCircle);
            g.Children.Add(blackDot);
            return g;
        }

        string glyph = name switch
        {
            "HIGHLIGHTS" => "\uE706",
            "SHADOWS" => "\uE708",
            "CONTRAST" => "\uE793",
            "BRIGHTNESS" => "\uEC8A",
            "SATURATION" => "\uE790",
            "VIBRANCE" => "\uE734",
            "WARMTH" => "\uE9CA",
            "TINT" => "\uEB42",
            "SHARPNESS" => "\uE8B8",
            "DEFINITION" => "\uE890",
            "NOISE REDUCTION" => "\uE9D5",
            "VIGNETTE" => "\uE80A",
            _ => "\uE793"
        };

        return new TextBlock
        {
            Text = glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private void OnAdjustButtonChecked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string name) return;
        bool wasHidden = AdjustRulerSlider.Opacity < 0.05;
        SelectedAdjust = name;
        SelectedAdjustLabel.Text = name;

        SyncAdjustRuler();

        AdjustRulerSlider.IsHitTestVisible = true;
        if (wasHidden)
        {
            var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            SelectedAdjustLabel.BeginAnimation(OpacityProperty, fadeIn);
            AdjustRulerSlider.BeginAnimation(OpacityProperty, fadeIn);
        }
        else
        {
            SelectedAdjustLabel.Opacity = 1.0;
            AdjustRulerSlider.Opacity = 1.0;
        }
    }

    private void OnAdjustValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSliderCallback || _restoringHistory || string.IsNullOrEmpty(SelectedAdjust)) return;
        double value = Math.Clamp(e.NewValue, AdjustmentFilters.Minimum(SelectedAdjust), 100);
        if (Math.Abs(value - AdjustValues[SelectedAdjust]) <= .001) return;
        RecordCurrentStateForUndo();
        AdjustValues[SelectedAdjust] = value;
        if (!_adjustDragActive) RefreshAdjustedPreview();
    }

    // -------------------------------------------------------------------
    // Playhead Scrubber — Persistent during drag, brief fade on click/tap
    // -------------------------------------------------------------------
    private void HookPlayheadThumbEvents()
    {
        PlayheadSlider.ApplyTemplate();
        if (PlayheadSlider.Template.FindName("PART_Track", PlayheadSlider) is Track track && track.Thumb is Thumb thumb)
        {
            _playheadThumb = thumb;
            thumb.DragStarted += OnPlayheadDragStarted;
            thumb.DragDelta += OnPlayheadDragDelta;
            thumb.DragCompleted += OnPlayheadDragCompleted;
            thumb.LostMouseCapture += OnPlayheadLostMouseCapture;
        }
        PlayheadSlider.ValueChanged += OnPlayheadValueChanged;
    }

    private void OnTimelinePreviewClick(object sender, MouseButtonEventArgs e)
    {
        // Show timestamp briefly when clicking/tapping the timeline track (outside trim handles)
        if (e.OriginalSource is DependencyObject src && IsDescendantOf(src, TrimHandlesCanvas)) return;
        if (_clips.Count > 0 && e.GetPosition(FilmstripWell).Y >= 0)
        {
            BeginStripScrub(e);
            return;
        }
        Dispatcher.BeginInvoke(ShowTimestampBriefly);
    }

    public void ShowTimestampBriefly()
    {
        if (_isDraggingPlayhead) return;
        ShowTimestampBubble();
        if (!_isPlaying) _timestampFadeTimer.Start();
    }

    private void ShowTimestampBubble()
    {
        _timestampFadeTimer.Stop();
        PlayheadTimestampBubble.BeginAnimation(OpacityProperty, null);
        PlayheadTimestampBubble.Opacity = 1.0;
        PlayheadTimestampBubble.Visibility = Visibility.Visible;
        UpdateTimestampBubblePositionAndText();
    }

    private void FadeOutTimestampBubble()
    {
        var anim = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(320));
        anim.Completed += (_, _) =>
        {
            if (!_isPlaying && !_isDraggingPlayhead && !_timestampFadeTimer.IsEnabled)
            {
                PlayheadTimestampBubble.Visibility = Visibility.Collapsed;
            }
        };
        PlayheadTimestampBubble.BeginAnimation(OpacityProperty, anim);
    }

    private void OnPlayheadDragStarted(object sender, DragStartedEventArgs e) => StartPlayheadDrag();

    private void StartPlayheadDrag()
    {
        _isDraggingPlayhead = true;
        BeginPreviewScrub();
        ShowTimestampBubble();
    }

    private void OnPlayheadDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_isDraggingPlayhead) UpdateTimestampBubblePositionAndText();
    }

    private void OnPlayheadDragCompleted(object sender, DragCompletedEventArgs e) => EndPlayheadDrag();

    private void OnPlayheadLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_isDraggingPlayhead) EndPlayheadDrag();
    }

    private void EndPlayheadDrag()
    {
        if (!_isDraggingPlayhead) return;
        HideTimestampBubbleImmediate();
        EndPreviewScrub();
    }

    private void OnPlayheadValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_suppressPlayheadClamp && !_updatingPlayheadFromPlayback)
            SeekDisplayTime(e.NewValue);
        UpdatePlayheadOverlayLine();
        if (_isDraggingPlayhead || PlayheadTimestampBubble.Visibility == Visibility.Visible)
            UpdateTimestampBubblePositionAndText();
        UpdateFrameStepButtons();
    }

    /// <summary>
    /// Returns the exact playable time range [trimStartSeconds, trimEndSeconds].
    /// Playhead visual clearance inside the handles is handled by PlayheadSlider.Margin,
    /// so endpoints always map to exact 0:00.0 and exact clip end (or trimmed endpoints).
    /// </summary>
    public (double MinValue, double MaxValue) GetPlayheadAllowedRange()
    {
        if (_clips.Count > 0)
        {
            return (0, DisplayDuration);
        }

        double minTime = Math.Round(_trimStartRatio * SampleDurationSeconds, 1);
        double maxTime = Math.Round(_trimEndRatio * SampleDurationSeconds, 1);
        if (_trimStartRatio <= EndpointEpsilon) minTime = 0.0;
        if (_trimEndRatio >= 1.0 - EndpointEpsilon) maxTime = SampleDurationSeconds;
        return (minTime, maxTime);
    }

    public void ClampPlayheadToTrimBounds()
    {
        if (_suppressPlayheadClamp) return;
        var (minV, maxV) = GetPlayheadAllowedRange();
        _suppressPlayheadClamp = true;
        PlayheadSlider.Minimum = minV;
        PlayheadSlider.Maximum = Math.Max(minV, maxV);
        PlayheadSlider.Value = Math.Clamp(PlayheadSlider.Value, PlayheadSlider.Minimum, PlayheadSlider.Maximum);
        _suppressPlayheadClamp = false;
        if (_clips.Count > 0)
            SetPlayheadFromPlayback(_editedPlayhead);
    }

    private void HideTimestampBubbleImmediate()
    {
        _timestampFadeTimer.Stop();
        _isDraggingPlayhead = false;
        PlayheadTimestampBubble.BeginAnimation(OpacityProperty, null);
        PlayheadTimestampBubble.Opacity = 0.0;
        PlayheadTimestampBubble.Visibility = Visibility.Collapsed;
    }

    private void UpdateTimestampBubblePositionAndText()
    {
        PlayheadTimestampText.Text = FormatTimelineTime(_clips.Count == 0 ? PlayheadSlider.Value : _editedPlayhead);
        PositionTimestampBubble();
    }

    private static string FormatTimelineTime(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}.{ts.Milliseconds / 100}";
    }

    private void UpdatePlayheadOverlayLine()
    {
        if (PlayheadOverlayLine == null || PlayheadOverlayCanvas == null || PlayheadSlider == null) return;
        double width = TimelineHost.ActualWidth;
        if (width <= 0) return;

        double centerX;
        if (_playheadThumb != null && _playheadThumb.IsLoaded && _playheadThumb.ActualWidth > 0)
        {
            centerX = _playheadThumb.TranslatePoint(new Point(_playheadThumb.ActualWidth / 2.0, 0), PlayheadOverlayCanvas).X;
        }
        else
        {
            double range = Math.Max(0.0001, PlayheadSlider.Maximum - PlayheadSlider.Minimum);
            double ratio = Math.Clamp((PlayheadSlider.Value - PlayheadSlider.Minimum) / range, 0.0, 1.0);
            double trackLeft = PlayheadSlider.Margin.Left + PlayheadThumbHalf;
            double trackRight = width - PlayheadSlider.Margin.Right - PlayheadThumbHalf;
            centerX = trackLeft + ratio * Math.Max(0, trackRight - trackLeft);
        }

        double left = centerX - (PlayheadOverlayLine.Width / 2.0);
        if (double.IsFinite(left) && Canvas.GetLeft(PlayheadOverlayLine) != left)
            Canvas.SetLeft(PlayheadOverlayLine, left);
    }

    private void UpdateStatusTextBounds()
    {
        if (PreviewStatusText == null || OpenVideoButton == null || ThemeToggleButton == null || TopRightButtons == null)
            return;

        double openWidth = OpenVideoButton.ActualWidth > 0 ? OpenVideoButton.ActualWidth : OpenVideoButton.DesiredSize.Width;
        if (openWidth <= 0) openWidth = 104.0;
        double pillWidth = HistoryPill.ActualWidth > 0 ? HistoryPill.ActualWidth : HistoryPillSlotWidth;
        double zoomPillWidth = PreviewZoomPill?.ActualWidth > 0 ? PreviewZoomPill.ActualWidth : HistoryPillSlotWidth;
        double gearWidth = ThemeToggleButton.ActualWidth > 0 ? ThemeToggleButton.ActualWidth : 34.0;

        double leftEdge = _historyPillVisible
            ? openWidth + HistoryPillGap + pillWidth + HistoryPillGap + zoomPillWidth + HistoryPillGap + gearWidth
            : openWidth + HistoryPillGap + gearWidth;
        double rightEdge = TopRightButtons.ActualWidth > 0 ? TopRightButtons.ActualWidth : TopRightButtons.DesiredSize.Width;
        if (rightEdge <= 0) rightEdge = 170.0;

        double symmetricPad = Math.Max(leftEdge, rightEdge) + 16.0;
        PreviewStatusText.Margin = new Thickness(symmetricPad, 0, symmetricPad, 0);
    }

    private void PositionTimestampBubble()
    {
        double width = TimelineHost.ActualWidth;
        if (width <= 0) return;

        double range = Math.Max(0.0001, PlayheadSlider.Maximum - PlayheadSlider.Minimum);
        double ratio = Math.Clamp((PlayheadSlider.Value - PlayheadSlider.Minimum) / range, 0.0, 1.0);

        PlayheadTimestampBubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double bubbleWidth = PlayheadTimestampBubble.DesiredSize.Width;

        double centerX = (_playheadThumb != null && _playheadThumb.IsLoaded)
            ? _playheadThumb.TranslatePoint(new Point(_playheadThumb.ActualWidth / 2.0, 0), TimestampOverlayCanvas).X
            : ratio * width;

        double left = Math.Clamp(centerX - (bubbleWidth / 2.0), 0, Math.Max(0, width - bubbleWidth));
        if (Canvas.GetLeft(PlayheadTimestampBubble) != left)
            Canvas.SetLeft(PlayheadTimestampBubble, left);
    }

    // -------------------------------------------------------------------
    // Trim Handles
    // -------------------------------------------------------------------
    private Thumb? _trimDragHandle;
    private double _trimDragX;
    private double _trimDragTime;

    private void OnTrimDragStarted(object sender, DragStartedEventArgs e)
    {
        _trimDragHandle = (Thumb)sender;
        _trimDragX = Mouse.GetPosition(TimelineHost).X;
        _trimDragPendingSnapshot = CaptureSnapshot();
        if (_selectedClip is { } clip)
            _trimDragTime = sender == TrimStartHandle ? clip.TrimStart : clip.TrimEnd;
        TrimTimestampBubble.Visibility = Visibility.Visible;
        UpdateTrimTimestamp();
    }

    private void OnTrimDragCompleted(object sender, DragCompletedEventArgs e)
    {
        _trimDragHandle = null;
        TrimTimestampBubble.Visibility = Visibility.Collapsed;
        if (_trimDragPendingSnapshot is { } before)
        {
            _trimDragPendingSnapshot = null;
            if (!e.Canceled && !SnapshotsEqual(before, CaptureSnapshot()))
                PushUndoSnapshot(before);
        }
    }

    private void UpdateTrimTimestamp()
    {
        if (_trimDragHandle is not { } handle) return;
        bool start = handle == TrimStartHandle;
        double seconds = _selectedClip is { } clip ? (start ? clip.TrimStart : clip.TrimEnd)
            : (start ? _trimStartRatio : _trimEndRatio) * SampleDurationSeconds;
        TrimTimestampText.Text = FormatTimelineTime(seconds);
        TrimTimestampBubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double labelWidth = TrimTimestampBubble.DesiredSize.Width;
        double center = start
            ? Canvas.GetLeft(handle) + HandleWidth / 2
            : Canvas.GetLeft(handle) + ClipCornerRadius + HandleWidth / 2;
        double viewportLeft = TimelineScrollViewer.HorizontalOffset;
        double viewportRight = Math.Min(GetTimelineWidth(), viewportLeft + TimelineScrollViewer.ViewportWidth);
        Canvas.SetLeft(TrimTimestampBubble, Math.Clamp(center - labelWidth / 2,
            viewportLeft, Math.Max(viewportLeft, viewportRight - labelWidth)));
        double handleTop = TrimHandlesCanvas.TranslatePoint(new Point(), TimestampOverlayCanvas).Y;
        Canvas.SetTop(TrimTimestampBubble, Math.Max(0, handleTop - TrimTimestampBubble.DesiredSize.Height - 1));
    }

    private void OnTrimStartDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_selectedClip != null)
        {
            TrimSelected(true, _trimDragTime + (Mouse.GetPosition(TimelineHost).X - _trimDragX) / SourceStripScale(_selectedClip));
            return;
        }
        double width = GetTimelineWidth();
        if (width <= HandleWidth) return;
        SetTrimRange(_trimStartRatio + (e.HorizontalChange / Math.Max(1.0, width - HandleWidth)), _trimEndRatio);
    }

    private void OnTrimEndDragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_selectedClip != null)
        {
            TrimSelected(false, _trimDragTime + (Mouse.GetPosition(TimelineHost).X - _trimDragX) / SourceStripScale(_selectedClip));
            return;
        }
        double width = GetTimelineWidth();
        if (width <= HandleWidth) return;
        SetTrimRange(_trimStartRatio, _trimEndRatio + (e.HorizontalChange / Math.Max(1.0, width - HandleWidth)));
    }

    public void SetTrimRange(double startRatio, double endRatio)
    {
        if (_selectedClip is { } clip)
        {
            double gap = Math.Min(.05, clip.Duration);
            double start = Math.Clamp(startRatio * clip.Duration, 0, clip.Duration - gap);
            SaveSelectedTrim(clip, start, Math.Clamp(endRatio * clip.Duration, start + gap, clip.Duration));
            return;
        }
        double s = Math.Clamp(startRatio, 0.0, 1.0);
        double e = Math.Clamp(endRatio, 0.0, 1.0);
        if (e - s < MinTrimGapRatio)
        {
            if (Math.Abs(s - _trimStartRatio) > Math.Abs(e - _trimEndRatio))
                s = Math.Max(0.0, e - MinTrimGapRatio);
            else
                e = Math.Min(1.0, s + MinTrimGapRatio);
        }
        _trimStartRatio = s;
        _trimEndRatio = e;
        UpdateTrimVisuals();
    }

    public void UpdateTrimVisuals()
    {
        double width = GetTimelineWidth();
        if (width <= HandleWidth) return;
        if (_selectedClip is { } selected)
        {
            UpdateSelectedTrimVisuals(selected, width);
            return;
        }

        double usableWidth = width - HandleWidth;
        TrimMaskCanvas.Clip = null;
        TrimStartHandle.ClearValue(WidthProperty);
        TrimEndHandle.ClearValue(WidthProperty);
        Canvas.SetLeft(TrimMaskLeft, 0);
        double startX = _trimStartRatio * usableWidth;
        double endX = _trimEndRatio * usableWidth;

        UpdateFilmstripClip();
        Canvas.SetLeft(TrimStartHandle, startX);
        Canvas.SetLeft(TrimEndHandle, endX - ClipCornerRadius);

        // Extend outside-range dim masks to the midpoint behind each handle so no bright pixels peek around rounded outer corners
        double leftMaskEnd = startX + (HandleWidth / 2.0);
        double rightMaskStart = endX + (HandleWidth / 2.0);
        TrimMaskLeft.Width = Math.Max(0, leftMaskEnd);
        TrimMaskRight.Width = Math.Max(0, width - rightMaskStart);
        Canvas.SetLeft(TrimMaskRight, rightMaskStart);

        double innerLeft = startX + HandleWidth;
        double innerWidth = Math.Max(0, endX - innerLeft);
        Canvas.SetLeft(TrimSelectionOutline, innerLeft);
        TrimSelectionOutline.Width = innerWidth;

        // Position PlayheadSlider so the vertical center line of its 18px thumb sits FLUSH
        // with the inside edge of the left trim handle (0:00.0) and right trim handle (clip end)!
        double rightMargin = (width - endX) - PlayheadThumbHalf;
        PlayheadSlider.Margin = new Thickness(innerLeft - PlayheadThumbHalf, 18, rightMargin, 0);

        UpdateTrimColors(_trimStartRatio > EndpointEpsilon || _trimEndRatio < (1.0 - EndpointEpsilon));
        ClampPlayheadToTrimBounds();
        UpdatePlayheadOverlayLine();
        UpdateTrimTimestamp();
    }

    private void UpdateTrimColors(bool isTrimmed)
    {
        string stateTag = isTrimmed ? "Active" : "Default";
        TrimStartHandle.Tag = stateTag;
        TrimEndHandle.Tag = stateTag;

        TrimSelectionOutline.SetResourceReference(
            Border.BorderBrushProperty,
            isTrimmed ? "Brush.TrimActive" : "Brush.TrimDefault");
    }

    // -------------------------------------------------------------------
    // Save Video Modal Pop-up
    // -------------------------------------------------------------------
    private void OnDoneClick(object sender, RoutedEventArgs e) => OpenSaveModal();

    public void RefreshDefaultExportName()
    {
        if (_userEditedSaveFileName) return;
        if (IsImageMode)
        {
            string baseName = !string.IsNullOrWhiteSpace(ActiveImageSourcePath)
                ? System.IO.Path.GetFileNameWithoutExtension(ActiveImageSourcePath)
                : "image";
            _saveBaseFileName = $"{baseName}{DefaultEditedSuffix}";
            return;
        }
        _saveBaseFileName = _clips.Count > 0
            ? $"{System.IO.Path.GetFileNameWithoutExtension(_clips[0].OriginalSource.LocalPath)}{DefaultEditedSuffix}"
            : $"Sample Video{DefaultEditedSuffix}";
    }

    public void OpenSaveModal()
    {
        if (IsVideoLoading)
        {
            SetPreviewStatus("Wait for the file to finish opening before saving.", transient: true);
            return;
        }
        if (_isPlaying) SetPreviewPlaying(false);
        _isClosingSaveModal = false;
        SaveVideoModalOverlay.BeginAnimation(OpacityProperty, null);
        SaveModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        SaveModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        RefreshDefaultExportName();
        UpdateSaveFilenameDisplay();
        _lastSavedExportPath = null;
        ExportOpenLocationButton.Visibility = Visibility.Collapsed;
        ApplySaveModalModeChrome();
        if (IsImageMode) PreparePhotoSave();
        SaveVideoModalOverlay.Opacity = 0.0;
        SaveModalCardScale.ScaleX = 0.94;
        SaveModalCardScale.ScaleY = 0.94;
        SaveVideoModalOverlay.Visibility = Visibility.Visible;
        SaveVideoModalOverlay.UpdateLayout();
        if (!IsImageMode)
        {
            UpdateSaveQualityIndicator(animate: false);
            InspectExportInputs();
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        SaveVideoModalOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        SaveModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        SaveModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    public void CloseSaveModal(bool animate = true)
    {
        if (_exportJob != null)
        {
            _exportJob.Cancel();
            return;
        }
        if (_isClosingSaveModal || SaveVideoModalOverlay.Visibility != Visibility.Visible) return;
        CancelExportInspection();
        CommitInlineFilenameEdit();

        if (!animate)
        {
            SaveVideoModalOverlay.BeginAnimation(OpacityProperty, null);
            SaveModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            SaveModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            SaveVideoModalOverlay.Visibility = Visibility.Collapsed;
            SaveVideoModalOverlay.Opacity = 1.0;
            SaveModalCardScale.ScaleX = 1.0;
            SaveModalCardScale.ScaleY = 1.0;
            return;
        }

        // Keep overlay active (swallowing clicks) until fade-out completes
        _isClosingSaveModal = true;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fadeOut = new DoubleAnimation(SaveVideoModalOverlay.Opacity, 0.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
        fadeOut.Completed += (_, _) =>
        {
            _isClosingSaveModal = false;
            SaveVideoModalOverlay.Visibility = Visibility.Collapsed;
            SaveVideoModalOverlay.BeginAnimation(OpacityProperty, null);
            SaveVideoModalOverlay.Opacity = 1.0;
            SaveModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            SaveModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            SaveModalCardScale.ScaleX = 1.0;
            SaveModalCardScale.ScaleY = 1.0;
        };
        SaveVideoModalOverlay.BeginAnimation(OpacityProperty, fadeOut);
        SaveModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        SaveModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
    }

    private void OnSaveQualityGridSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (SaveVideoModalOverlay.Visibility == Visibility.Visible) UpdateSaveQualityIndicator(animate: false);
    }

    private void OnSaveModalBackdropClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseSaveModal(animate: true);
    }
    private void OnSaveModalCardClick(object sender, MouseButtonEventArgs e) => e.Handled = true;
    private void OnSaveModalCancelClick(object sender, RoutedEventArgs e) => CloseSaveModal(animate: true);

    private void OnSaveQualityChecked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tagStr || !int.TryParse(tagStr, out int index))
            return;
        _selectedSaveQualityIndex = index;
        if (SaveCustomOptionsPanel != null)
        {
            SaveCustomOptionsPanel.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_isLoaded && SaveVideoModalOverlay.Visibility == Visibility.Visible)
        {
            UpdateSaveQualityIndicator(animate: true);
            RefreshExportPlan();
        }
    }

    public void UpdateSaveQualityIndicator(bool animate) =>
        SlideIndicator(SaveQualityGrid, SaveQualityIndicator, SaveQualityIndicatorTransform, _selectedSaveQualityIndex, 2, animate);

    private void OnSaveFilenameLinkClick(object sender, RoutedEventArgs e)
    {
        SaveFilenameLink.Visibility = Visibility.Collapsed;
        SaveFilenameTextBox.Text = _saveBaseFileName;
        SaveFilenameTextBox.Visibility = Visibility.Visible;
        SaveFilenameTextBox.Focus();
        SaveFilenameTextBox.SelectAll();
    }

    private void OnSaveFilenameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitInlineFilenameEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            SaveFilenameTextBox.Visibility = Visibility.Collapsed;
            SaveFilenameLink.Visibility = Visibility.Visible;
            e.Handled = true;
        }
    }

    private void OnSaveFilenameLostFocus(object sender, RoutedEventArgs e) => CommitInlineFilenameEdit();

    private void CommitInlineFilenameEdit()
    {
        if (SaveFilenameTextBox.Visibility != Visibility.Visible) return;
        string trimmed = SaveFilenameTextBox.Text.Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            _saveBaseFileName = System.IO.Path.GetFileNameWithoutExtension(trimmed);
            if (string.IsNullOrWhiteSpace(_saveBaseFileName)) _saveBaseFileName = trimmed;
            _userEditedSaveFileName = true;
        }
        SaveFilenameTextBox.Visibility = Visibility.Collapsed;
        UpdateSaveFilenameDisplay();
        SaveFilenameLink.Visibility = Visibility.Visible;
    }

    private void UpdateSaveFilenameDisplay()
    {
        if (SaveFilenameLink == null) return;
        string ext = IsImageMode ? SaveImageExtension.ToLowerInvariant() : SaveContainer.ToLowerInvariant();
        SaveFilenameLink.Content = $"{_saveBaseFileName}.{ext}";
    }

    // -------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------
    private static void SlideIndicator(Grid grid, Border indicator, TranslateTransform transform, int index, int count, bool animate)
    {
        if (grid == null || indicator == null) return;
        double totalWidth = grid.ActualWidth;
        if (totalWidth <= 0) totalWidth = grid.Width;
        if (double.IsNaN(totalWidth) || totalWidth <= 0) return;

        double segWidth = totalWidth / count;
        double targetX = index * segWidth;
        indicator.Width = segWidth;

        if (!animate)
        {
            transform.BeginAnimation(TranslateTransform.XProperty, null);
            transform.X = targetX;
            return;
        }

        transform.BeginAnimation(
            TranslateTransform.XProperty,
            new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(190))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
    }

    private static bool IsDescendantOf(DependencyObject node, DependencyObject ancestor)
    {
        DependencyObject? curr = node;
        while (curr != null)
        {
            if (ReferenceEquals(curr, ancestor)) return true;
            curr = curr is Visual ? VisualTreeHelper.GetParent(curr) : LogicalTreeHelper.GetParent(curr);
        }
        return false;
    }
}

internal static class ShapeExtensions
{
    public static T WithDynamicStroke<T>(this T shape, string resourceKey) where T : Shape
    {
        shape.SetResourceReference(Shape.StrokeProperty, resourceKey);
        return shape;
    }
}
