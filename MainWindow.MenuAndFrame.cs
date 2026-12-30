using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using REViceEditor.Export;

namespace REViceEditor;

public sealed record HistoryEntryItem(string Id, string FileName, string FullPath, bool IsVideo,
    string FileType = "", DateTimeOffset SavedAt = default);

public partial class MainWindow
{
    // Continuous 0.1x-per-tick scale for Adjust Video Speed custom ruler:
    //   tick -9 => 0.1x, tick 0 => 1.0x (exact visual center), tick +70 => 8.0x.
    //   Whole numbers (1..8) are prominent major ticks.
    private static readonly string[] SpeedPresetLabels = ["0.5x", "1.0x", "1.5x", "2.0x", "Custom"];

    private int _selectedSpeedPresetIndex = 1; // 1.0x default
    private double _draftVideoSpeed = 1.0;
    private bool _isClosingAdjustSpeedModal;
    private bool _suppressSpeedRulerCallback;
    private bool _syncingSpeedPreset;
    private TimelineClip? _speedDialogClip;
    private bool _isHistorySubmenuOpen;
    private DispatcherTimer? _historyTimestampTimer;

    public bool IsHistoryTimestampTimerRunning => _historyTimestampTimer?.IsEnabled == true;

    public double DraftVideoSpeed => _draftVideoSpeed;
    public string SelectedSpeedPreset => SpeedPresetLabels[_selectedSpeedPresetIndex];
    public bool IsAdjustSpeedModalOpen => AdjustSpeedModalOverlay.Visibility == Visibility.Visible;
    public bool IsHistorySubmenuOpen => _isHistorySubmenuOpen;
    public ObservableCollection<HistoryEntryItem> HistoryEntries { get; } = new();

    public event Action<double, string>? AdjustSpeedSaved;
    public event EventHandler? AdjustSpeedCanceled;
    public event Action<double>? AdjustSpeedInlineCommitted;
    public ICommand? ClearAllHistoryCommand { get; set; }
    public event EventHandler? HistoryClearAllRequested;
    public event Action<HistoryEntryItem>? HistoryEntryOpenRequested;
    public event Action<HistoryEntryItem>? HistoryEntryShowInExplorerRequested;
    public event Action<HistoryEntryItem>? HistoryEntryRemoved;
    // -------------------------------------------------------------------
    // Exposed Codex hooks for Save Video Frame dialog
    // -------------------------------------------------------------------
    private int _selectedSaveFrameFormatIndex; // 0 = JPG, 1 = PNG
    private string _saveFrameBaseFileName = "Sample Video Frame";
    private bool _userEditedSaveFrameFileName;
    private bool _isClosingMainMenu;
    private bool _isClosingSaveFrameModal;
    private bool _isAppearanceSubmenuOpen;
    private BitmapSource? _capturedVideoFrame;
    private CancellationTokenSource? _frameCaptureJob;
    private bool _isSavingVideoFrame;

    private bool CanCaptureVideoFrame => _activeClip?.View.IsVisible == true && _playbackItem != null
        && PreviewMediaHost.ActualWidth >= 1 && PreviewMediaHost.ActualHeight >= 1;

    public string SaveFrameBaseFileName => _saveFrameBaseFileName;
    public string SaveFrameFormat => _selectedSaveFrameFormatIndex == 1 ? "PNG" : "JPG";
    public bool IsMainMenuOpen => MainMenuPopupOverlay.Visibility == Visibility.Visible;
    public bool IsAppearanceSubmenuOpen => _isAppearanceSubmenuOpen;
    public bool IsSaveFrameModalOpen => SaveFrameModalOverlay.Visibility == Visibility.Visible;

    public ICommand? SaveFrameCommand { get; set; }
    public event Action<string, string>? SaveFrameRequested; // (baseFileName, format "JPG"|"PNG")

    // -------------------------------------------------------------------
    // Exposed Codex hooks for Video Speed & inline numeric editors
    // -------------------------------------------------------------------
    public double VideoSpeed => _selectedClip?.Speed ?? 1;
    public event Action<double>? AudioVolumeCommitted;
    public event EventHandler? AudioVolumeCanceled;

    private void OnSpeedToggleClick(object sender, RoutedEventArgs e)
    {
        // Leave the timeline scrollbar in place and open the Adjust Video Speed modal.
        if (SpeedToggleButton != null) SpeedToggleButton.IsChecked = false;
        OpenAdjustSpeedModal();
    }

    public static double SpeedFromRulerTick(double tick) =>
        Math.Clamp(Math.Round(1.0 + (Math.Round(tick) * 0.1), 1), 0.1, 8.0);

    public static double RulerTickFromSpeed(double speed) =>
        Math.Clamp(Math.Round((speed - 1.0) * 10.0, 8), -9, 70);

    public void OpenAdjustSpeedModal()
    {
        if (IsAdjustSpeedModalOpen || _selectedClip is not { } clip) return;
        if (_isPlaying) SetPreviewPlaying(false, capturePosition: true);
        _speedDialogClip = clip;
        _isClosingAdjustSpeedModal = false;
        _draftVideoSpeed = VideoSpeed;
        _selectedSpeedPresetIndex = FindSpeedPresetIndex(_draftVideoSpeed);

        AdjustSpeedRulerSlider.ShowDragReadout = false;
        AdjustSpeedRulerSlider.DefaultValue = 0.0; // 1.0x neutral speed
        AdjustSpeedRulerSlider.IsMajorTickPredicate = tick =>
            Math.Abs(tick - (-9)) < 0.01 || (tick >= 0 && Math.Abs(tick % 10) < 0.01);
        AdjustSpeedRulerSlider.ValueFormatter = tick => $"{SpeedFromRulerTick(tick):0.0}x";
        AdjustSpeedRulerSlider.DragPreviewChanged -= OnAdjustSpeedRulerDragPreview;
        AdjustSpeedRulerSlider.DragPreviewChanged += OnAdjustSpeedRulerDragPreview;
        UpdateSpeedPresetCheckedState();
        SyncAdjustSpeedRulerVisibility(animate: false);

        AdjustSpeedModalOverlay.BeginAnimation(OpacityProperty, null);
        AdjustSpeedModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        AdjustSpeedModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        AdjustSpeedModalOverlay.Opacity = 0.0;
        AdjustSpeedModalCardScale.ScaleX = 0.94;
        AdjustSpeedModalCardScale.ScaleY = 0.94;
        AdjustSpeedModalOverlay.Visibility = Visibility.Visible;
        AdjustSpeedModalOverlay.UpdateLayout();
        AdjustSpeedCancelButton.Focus();
        UpdateAdjustSpeedPresetIndicator(animate: false);

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        AdjustSpeedModalOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        AdjustSpeedModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        AdjustSpeedModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    public void CloseAdjustSpeedModal(bool animate = true, bool canceled = true)
    {
        if (_isClosingAdjustSpeedModal || AdjustSpeedModalOverlay.Visibility != Visibility.Visible) return;
        _speedDialogClip = null;
        CancelAdjustSpeedValueEdit();
        AdjustSpeedRulerSlider.CancelDrag();
        if (canceled)
        {
            _draftVideoSpeed = VideoSpeed;
            AdjustSpeedCanceled?.Invoke(this, EventArgs.Empty);
        }

        if (!animate)
        {
            AdjustSpeedModalOverlay.BeginAnimation(OpacityProperty, null);
            AdjustSpeedModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            AdjustSpeedModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            AdjustSpeedModalOverlay.Visibility = Visibility.Collapsed;
            AdjustSpeedModalOverlay.Opacity = 1.0;
            AdjustSpeedModalCardScale.ScaleX = 1.0;
            AdjustSpeedModalCardScale.ScaleY = 1.0;
            return;
        }

        _isClosingAdjustSpeedModal = true;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fadeOut = new DoubleAnimation(AdjustSpeedModalOverlay.Opacity, 0.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
        fadeOut.Completed += (_, _) =>
        {
            _isClosingAdjustSpeedModal = false;
            AdjustSpeedModalOverlay.Visibility = Visibility.Collapsed;
            AdjustSpeedModalOverlay.BeginAnimation(OpacityProperty, null);
            AdjustSpeedModalOverlay.Opacity = 1.0;
            AdjustSpeedModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            AdjustSpeedModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            AdjustSpeedModalCardScale.ScaleX = 1.0;
            AdjustSpeedModalCardScale.ScaleY = 1.0;
        };
        AdjustSpeedModalOverlay.BeginAnimation(OpacityProperty, fadeOut);
        AdjustSpeedModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        AdjustSpeedModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
    }

    private static int FindSpeedPresetIndex(double speed)
    {
        if (speed == 0.5) return 0;
        if (speed == 1.0) return 1;
        if (speed == 1.5) return 2;
        if (speed == 2.0) return 3;
        return 4;
    }

    private void UpdateSpeedPresetCheckedState()
    {
        if (SpeedPreset05Tab == null) return;
        _syncingSpeedPreset = true;
        var tabs = new[] { SpeedPreset05Tab, SpeedPreset10Tab, SpeedPreset15Tab, SpeedPreset20Tab, SpeedPresetCustomTab };
        tabs[_selectedSpeedPresetIndex].IsChecked = true;
        _syncingSpeedPreset = false;
    }

    private void OnSpeedPresetChecked(object sender, RoutedEventArgs e)
    {
        if (_syncingSpeedPreset || sender is not RadioButton rb || rb.Tag is not string tagStr || !int.TryParse(tagStr, out int index))
            return;
        _selectedSpeedPresetIndex = index;
        if (index < 4)
        {
            _draftVideoSpeed = index switch { 0 => 0.5, 1 => 1.0, 2 => 1.5, 3 => 2.0, _ => 1.0 };
        }

        if (_isLoaded && AdjustSpeedModalOverlay.Visibility == Visibility.Visible)
        {
            UpdateAdjustSpeedPresetIndicator(animate: true);
            SyncAdjustSpeedRulerVisibility(animate: true);
        }
    }

    private void OnAdjustSpeedPresetGridSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (AdjustSpeedModalOverlay.Visibility == Visibility.Visible)
            UpdateAdjustSpeedPresetIndicator(animate: false);
    }

    public void UpdateAdjustSpeedPresetIndicator(bool animate) =>
        SlideIndicator(AdjustSpeedPresetGrid, AdjustSpeedPresetIndicator, AdjustSpeedPresetIndicatorTransform, _selectedSpeedPresetIndex, 5, animate);

    private void SyncAdjustSpeedRulerVisibility(bool animate)
    {
        bool show = _selectedSpeedPresetIndex == 4;
        AdjustSpeedCustomPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        AdjustSpeedRulerSlider.IsHitTestVisible = show;
        if (show)
        {
            _suppressSpeedRulerCallback = true;
            AdjustSpeedRulerSlider.Value = RulerTickFromSpeed(_draftVideoSpeed);
            _suppressSpeedRulerCallback = false;
            UpdateAdjustSpeedReadout();
        }
        if (animate && show)
        {
            AdjustSpeedCustomPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
        else
        {
            AdjustSpeedCustomPanel.BeginAnimation(OpacityProperty, null);
            AdjustSpeedCustomPanel.Opacity = show ? 1.0 : 0.0;
        }
    }

    private void OnAdjustSpeedRulerDragPreview(double? liveTick)
    {
        double speed = liveTick.HasValue
            ? SpeedFromRulerTick(liveTick.Value)
            : SpeedFromRulerTick(AdjustSpeedRulerSlider.Value);
        _draftVideoSpeed = speed;
        UpdateAdjustSpeedReadout();
    }

    private void OnAdjustSpeedRulerValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressSpeedRulerCallback) return;
        _draftVideoSpeed = SpeedFromRulerTick(e.NewValue);
        UpdateAdjustSpeedReadout();
    }

    private void UpdateAdjustSpeedReadout()
    {
        if (AdjustSpeedValueLabel != null)
            AdjustSpeedValueLabel.Text = $"{_draftVideoSpeed:0.0########}x";
    }

    private void OnAdjustSpeedValueClick(object sender, RoutedEventArgs e)
    {
        AdjustSpeedValueButton.Visibility = Visibility.Collapsed;
        AdjustSpeedValueTextBox.Text = $"{_draftVideoSpeed:0.0########}";
        AdjustSpeedValueEditHost.Visibility = Visibility.Visible;
        AdjustSpeedValueTextBox.Focus();
        AdjustSpeedValueTextBox.SelectAll();
    }

    private void OnAdjustSpeedValueTextBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitAdjustSpeedValueEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelAdjustSpeedValueEdit();
            e.Handled = true;
        }
    }

    private void OnAdjustSpeedValueTextBoxLostFocus(object sender, RoutedEventArgs e) => CommitAdjustSpeedValueEdit();

    public void CommitAdjustSpeedValueEdit()
    {
        if (AdjustSpeedValueEditHost.Visibility != Visibility.Visible) return;
        string text = AdjustSpeedValueTextBox.Text;
        CancelAdjustSpeedValueEdit();
        // Match the precision used to pass the rate to FFmpeg.
        if (TryReadInlineNumber(text, 0.1, 8.0, out double parsed, decimalPlaces: 9))
        {
            _draftVideoSpeed = parsed;
            _suppressSpeedRulerCallback = true;
            AdjustSpeedRulerSlider.Value = RulerTickFromSpeed(parsed);
            _suppressSpeedRulerCallback = false;
            UpdateAdjustSpeedReadout();
            AdjustSpeedInlineCommitted?.Invoke(parsed);
        }
    }

    public void CancelAdjustSpeedValueEdit()
    {
        if (AdjustSpeedValueEditHost.Visibility != Visibility.Visible) return;
        AdjustSpeedValueEditHost.Visibility = Visibility.Collapsed;
        AdjustSpeedValueButton.Visibility = Visibility.Visible;
    }

    private void OnAdjustSpeedBackdropClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseAdjustSpeedModal(animate: true, canceled: true);
    }

    private void OnAdjustSpeedCardClick(object sender, MouseButtonEventArgs e)
    {
        if (!AdjustSpeedValueTextBox.IsMouseOver) CommitAdjustSpeedValueEdit();
        e.Handled = true;
    }
    private void OnAdjustSpeedCancelClick(object sender, RoutedEventArgs e) => CloseAdjustSpeedModal(animate: true, canceled: true);

    private void OnAdjustSpeedSaveClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_isClosingAdjustSpeedModal || _speedDialogClip == null) return;
        if (_speedDialogClip != _selectedClip || !_clips.Contains(_speedDialogClip))
        {
            CloseAdjustSpeedModal();
            return;
        }
        CommitAdjustSpeedValueEdit();
        double speed = _draftVideoSpeed;
        string preset = SelectedSpeedPreset;
        CloseAdjustSpeedModal(animate: true, canceled: false);
        SetSelectedSpeed(speed);
        AdjustSpeedSaved?.Invoke(speed, preset);
    }

    // -------------------------------------------------------------------
    // History Submenu Panel
    // -------------------------------------------------------------------
    private void OnMenuHistoryClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        SetHistorySubmenuOpen(!_isHistorySubmenuOpen, animate: true);
    }

    public void SetHistorySubmenuOpen(bool open, bool animate = true)
    {
        _isHistorySubmenuOpen = open;
        if (open)
        {
            SetHistoryUnread(false);
            _isAppearanceSubmenuOpen = false;
            AppearanceSubmenuCard.Visibility = Visibility.Collapsed;
            RebuildHistoryListUI();
            RefreshHistoryTimestamps();
            PositionMainMenu();
        }

        if (!animate)
        {
            HistorySubmenuCard.BeginAnimation(OpacityProperty, null);
            HistorySubmenuTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            HistorySubmenuCard.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            HistorySubmenuCard.Opacity = open ? 1.0 : 0.0;
            HistorySubmenuTranslate.X = 0;
            return;
        }

        var ease = new CubicEase { EasingMode = open ? EasingMode.EaseOut : EasingMode.EaseIn };
        if (open)
        {
            HistorySubmenuCard.Visibility = Visibility.Visible;
            HistorySubmenuCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            HistorySubmenuTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-6.0, 0.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        }
        else
        {
            var fade = new DoubleAnimation(HistorySubmenuCard.Opacity, 0.0, TimeSpan.FromMilliseconds(110)) { EasingFunction = ease };
            fade.Completed += (_, _) =>
            {
                if (!_isHistorySubmenuOpen)
                    HistorySubmenuCard.Visibility = Visibility.Collapsed;
            };
            HistorySubmenuCard.BeginAnimation(OpacityProperty, fade);
        }
    }

    private void UpdateHistoryHeader()
    {
        int count = HistoryEntries.Count;
        if (HistoryHeaderCountText != null)
            HistoryHeaderCountText.Text = count == 0 ? "No File Saved" : $"({count}) Saved Items";
        if (HistoryClearAllButton != null)
            HistoryClearAllButton.IsEnabled = count > 0;
    }

    private bool _isClearingHistory;

    private sealed record HistoryEntryVisual(
        HistoryEntryItem Entry,
        Grid Wrapper,
        Border Card,
        Grid ContentHost,
        BlurEffect Blur,
        Button RemoveButton,
        TextBlock TimestampText);

    public static string FormatHistoryTimestamp(DateTimeOffset savedAt, DateTimeOffset now)
    {
        if (savedAt == default) return "";
        var savedLocal = savedAt.ToLocalTime();
        var nowLocal = now.ToLocalTime();
        var elapsed = nowLocal - savedLocal;
        if (elapsed.TotalSeconds < 60) return "Just now";
        long mins = (long)Math.Floor(elapsed.TotalMinutes);
        if (mins == 1) return "A minute ago";
        if (mins < 60) return $"{mins} minutes ago";
        long hours = (long)Math.Floor(elapsed.TotalHours);
        if (hours == 1) return "An hour ago";
        if (hours < 24) return $"{hours} hours ago";
        long days = (long)Math.Floor(elapsed.TotalDays);
        if (days == 1) return "A day ago";
        if (days < 7) return $"{days} days ago";
        if (days < 14) return "A week ago";
        if (days < 30) return $"{days / 7} weeks ago";
        if (days <= 60) return "A month ago";
        return savedLocal.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture);
    }

    private void StartHistoryTimestampTimer()
    {
        RefreshHistoryTimestamps();
        if (_historyTimestampTimer == null)
        {
            _historyTimestampTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(15)
            };
            _historyTimestampTimer.Tick += (_, _) =>
            {
                if (MainMenuPopupOverlay.Visibility != Visibility.Visible || _isClosingMainMenu)
                {
                    StopHistoryTimestampTimer();
                    return;
                }
                RefreshHistoryTimestamps();
            };
        }
        if (!_historyTimestampTimer.IsEnabled)
            _historyTimestampTimer.Start();
    }

    private void StopHistoryTimestampTimer() => _historyTimestampTimer?.Stop();

    private void RefreshHistoryTimestamps()
    {
        var now = DateTimeOffset.Now;
        foreach (var wrapper in HistoryEntriesPanel.Children.OfType<Grid>())
        {
            if (wrapper.Tag is HistoryEntryVisual visual)
                visual.TimestampText.Text = FormatHistoryTimestamp(visual.Entry.SavedAt, now);
        }
    }

    private void OnHistoryClearAllClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_isClearingHistory || HistoryEntries.Count == 0 || !ClearSavedHistory()) return;
        _isClearingHistory = true;
        if (HistoryClearAllButton != null)
            HistoryClearAllButton.IsEnabled = false;
        if (ClearAllHistoryCommand?.CanExecute(null) == true)
            ClearAllHistoryCommand.Execute(null);
        HistoryClearAllRequested?.Invoke(this, EventArgs.Empty);

        var visuals = HistoryEntriesPanel.Children
            .OfType<Grid>()
            .Select(w => w.Tag as HistoryEntryVisual)
            .Where(v => v != null)
            .Cast<HistoryEntryVisual>()
            .ToList();

        if (visuals.Count == 0)
        {
            HistoryEntriesPanel.Children.Clear();
            UpdateHistoryHeader();
            _isClearingHistory = false;
            return;
        }

        // Disable all entries immediately so nothing can be clicked mid-clear
        foreach (var v in visuals)
        {
            v.Wrapper.IsHitTestVisible = false;
            v.Wrapper.IsEnabled = false;
            v.RemoveButton.Visibility = Visibility.Collapsed;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        bool outlineStarted = false;
        bool collapseStarted = false;

        // Stage 1: simultaneously blur & fade content on ALL cards (180 ms)
        for (int i = 0; i < visuals.Count; i++)
        {
            var v = visuals[i];
            var contentFade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease };
            v.Blur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(0.0, 8.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            if (i == 0)
            {
                contentFade.Completed += (_, _) =>
                {
                    if (outlineStarted) return;
                    outlineStarted = true;

                    // Stage 2: simultaneously fade rounded outlines on ALL cards (140 ms)
                    for (int j = 0; j < visuals.Count; j++)
                    {
                        var vj = visuals[j];
                        var outlineFade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
                        if (j == 0)
                        {
                            outlineFade.Completed += (_, _) =>
                            {
                                if (collapseStarted) return;
                                collapseStarted = true;

                                // Stage 3: simultaneously collapse all cards & smoothly animate the ScrollViewer height to 0 (200 ms)
                                double startListHeight = HistoryScrollViewer.ActualHeight;
                                HistoryScrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
                                if (startListHeight > 0)
                                    HistoryScrollViewer.Height = startListHeight;

                                foreach (var vk in visuals)
                                {
                                    double h = vk.Wrapper.ActualHeight > 0 ? vk.Wrapper.ActualHeight : 54;
                                    vk.Wrapper.Height = h;
                                    vk.Wrapper.BeginAnimation(HeightProperty, new DoubleAnimation(h, 0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                                    vk.Wrapper.BeginAnimation(MarginProperty, new ThicknessAnimation(new Thickness(0), TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
                                }

                                var listCollapse = new DoubleAnimation(startListHeight, 0.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
                                listCollapse.Completed += (_, _) =>
                                {
                                    HistoryEntriesPanel.Children.Clear();
                                    HistoryScrollViewer.BeginAnimation(HeightProperty, null);
                                    HistoryScrollViewer.Height = double.NaN;
                                    HistoryScrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                                    UpdateHistoryHeader();
                                    _isClearingHistory = false;
                                };
                                HistoryScrollViewer.BeginAnimation(HeightProperty, listCollapse);
                            };
                        }
                        vj.Card.BeginAnimation(OpacityProperty, outlineFade);
                    }
                };
            }
            v.ContentHost.BeginAnimation(OpacityProperty, contentFade);
        }
    }

    /// <summary>
    /// Middle-truncates a filename on a single line while preserving the last 2 characters of the base name
    /// and the full extension (e.g. "thisfilenameistoolong.mp4" -> "thisfilena...ng.mp4").
    /// </summary>
    public static string MiddleTruncateFileName(string fileName, double availableWidth, Typeface typeface, double fontSize, double pixelsPerDip)
    {
        if (string.IsNullOrEmpty(fileName) || availableWidth <= 0) return fileName;

        double Measure(string s) => new FormattedText(
            s, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            typeface, fontSize, Brushes.Black, pixelsPerDip).Width;

        if (Measure(fileName) <= availableWidth) return fileName;

        string ext = Path.GetExtension(fileName);
        string baseName = Path.GetFileNameWithoutExtension(fileName);
        if (baseName.Length <= 3) return fileName;

        string tail = baseName.Substring(baseName.Length - 2) + ext;
        int lo = 1, hi = baseName.Length - 2;
        string best = baseName[..1] + "..." + tail;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            string candidate = baseName[..mid] + "..." + tail;
            if (Measure(candidate) <= availableWidth)
            {
                best = candidate;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }
        return best;
    }

    private void RebuildHistoryListUI()
    {
        UpdateHistoryHeader();
        HistoryEntriesPanel.Children.Clear();
        if (HistoryEntries.Count == 0)
            return;

        foreach (var entry in HistoryEntries)
            HistoryEntriesPanel.Children.Add(CreateHistoryEntryElement(entry));
    }

    private FrameworkElement CreateHistoryEntryElement(HistoryEntryItem entry)
    {
        var blur = new BlurEffect { Radius = 0 };

        // Outer wrapper uses symmetric left/right margins so the card stays visually centered
        // even with the overhanging circular X button on the top-right corner
        var entryWrapper = new Grid { Margin = new Thickness(8, 6, 8, 2) };

        var outerBorder = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            SnapsToDevicePixels = true,
            Tag = entry
        };
        outerBorder.SetResourceReference(Border.BackgroundProperty, "Brush.OpenPillBg");
        outerBorder.SetResourceReference(Border.BorderBrushProperty, "Brush.OpenPillBorder");

        var contentHost = new Grid { Effect = blur, Margin = new Thickness(10, 8, 12, 8) };
        contentHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        contentHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icon = new TextBlock
        {
            Text = entry.IsVideo ? "\uE714" : "\uEB9F",
            FontFamily = (FontFamily)FindResource("Font.Icons"),
            FontSize = 15,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextSecondary");
        Grid.SetColumn(icon, 0);

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var fontFamily = (FontFamily)FindResource("Font.Primary");
        var typeface = new Typeface(fontFamily, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        string displayText = MiddleTruncateFileName(entry.FileName, availableWidth: 214, typeface, fontSize: 12.2, pixelsPerDip: dip);

        var nameText = new TextBlock
        {
            Text = displayText,
            FontSize = 12.2,
            FontWeight = FontWeights.Medium,
            TextWrapping = TextWrapping.NoWrap,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center
        };
        nameText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextPrimary");

        var timestampText = new TextBlock
        {
            Text = FormatHistoryTimestamp(entry.SavedAt, DateTimeOffset.Now),
            FontSize = 10.5,
            FontWeight = FontWeights.Normal,
            Margin = new Thickness(0, 2, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            IsHitTestVisible = false
        };
        timestampText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");

        textStack.Children.Add(nameText);
        textStack.Children.Add(timestampText);
        Grid.SetColumn(textStack, 1);

        contentHost.Children.Add(icon);
        contentHost.Children.Add(textStack);

        var mainBtn = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Cursor = Cursors.Hand,
            ToolTip = entry.SavedAt == default ? entry.FullPath : $"{entry.FullPath}\n{entry.SavedAt.ToLocalTime():g}"
        };
        AutomationProperties.SetName(mainBtn, $"Open {entry.FileName}");
        var hitArea = new FrameworkElementFactory(typeof(Border));
        hitArea.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        mainBtn.Template = new ControlTemplate(typeof(Button)) { VisualTree = hitArea };
        mainBtn.Click += (_, e) =>
        {
            e.Handled = true;
            OpenHistoryEntry(entry);
        };

        icon.IsHitTestVisible = false;
        var cardContent = new Grid();
        cardContent.Children.Add(mainBtn);
        cardContent.Children.Add(contentHost);
        outerBorder.Child = cardContent;

        // Overlapping circular X button (shown ONLY while pointer hovers over this entry, including the overlapping X itself)
        var removeBtn = new Button
        {
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -7, -7, 0),
            Cursor = Cursors.Hand,
            ToolTip = "Remove from History",
            Opacity = 0.0,
            IsHitTestVisible = false,
            Content = new TextBlock
            {
                Text = "\uE711",
                FontFamily = (FontFamily)FindResource("Font.Icons"),
                FontSize = 8.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        removeBtn.SetResourceReference(Control.BackgroundProperty, "Brush.FloatingPanel");
        removeBtn.SetResourceReference(Control.BorderBrushProperty, "Brush.OpenPillBorder");
        removeBtn.SetResourceReference(Control.ForegroundProperty, "Brush.TextSecondary");
        removeBtn.Template = new ControlTemplate(typeof(Button))
        {
            VisualTree = CreateOverlappingCloseTemplate()
        };
        AutomationProperties.SetName(removeBtn, $"Remove {entry.FileName} from History");
        removeBtn.Click += (_, e) =>
        {
            e.Handled = true;
            AnimateRemoveHistoryEntry(entry, entryWrapper, outerBorder, contentHost, blur, removeBtn);
        };

        Panel.SetZIndex(removeBtn, 2);
        entryWrapper.Children.Add(outerBorder);
        entryWrapper.Children.Add(removeBtn);
        entryWrapper.Tag = new HistoryEntryVisual(entry, entryWrapper, outerBorder, contentHost, blur, removeBtn, timestampText);

        void SetRemoveVisible(bool visible)
        {
            removeBtn.IsHitTestVisible = visible;
            removeBtn.BeginAnimation(OpacityProperty, new DoubleAnimation(visible ? 1.0 : 0.0, TimeSpan.FromMilliseconds(110)));
            outerBorder.SetResourceReference(Border.BackgroundProperty, visible ? "Brush.OpenPillHover" : "Brush.OpenPillBg");
        }

        entryWrapper.MouseEnter += (_, _) => SetRemoveVisible(true);
        entryWrapper.MouseLeave += (_, _) => { if (!entryWrapper.IsKeyboardFocusWithin) SetRemoveVisible(false); };
        entryWrapper.GotKeyboardFocus += (_, _) => SetRemoveVisible(true);
        entryWrapper.LostKeyboardFocus += (_, _) => { if (!entryWrapper.IsMouseOver) SetRemoveVisible(false); };

        return entryWrapper;
    }

    private static FrameworkElementFactory CreateOverlappingCloseTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Control.Background)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding(nameof(Control.BorderBrush)) { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        return border;
    }

    /// <summary>
    /// Staged removal animation:
    ///  1. Blur & fade entry content until only the rounded outline remains (180 ms).
    ///  2. Fade out the rounded outline (140 ms).
    ///  3. Collapse height & margin (180 ms), then remove the item and update the header.
    /// </summary>
    public void AnimateRemoveHistoryEntry(HistoryEntryItem entry, Grid wrapper, Border card, Grid contentHost, BlurEffect blur, UIElement removeBtn)
    {
        if (!RemoveSavedHistoryEntry(entry)) return;
        UpdateHistoryHeader();
        wrapper.IsHitTestVisible = false;
        wrapper.IsEnabled = false;
        removeBtn.Visibility = Visibility.Collapsed;
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };

        var contentFade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease };
        blur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(0.0, 8.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        contentFade.Completed += (_, _) =>
        {
            var outlineFade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
            outlineFade.Completed += (_, _) =>
            {
                double startH = wrapper.ActualHeight > 0 ? wrapper.ActualHeight : 54;
                wrapper.Height = startH;
                var collapse = new DoubleAnimation(startH, 0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease };
                wrapper.BeginAnimation(MarginProperty, new ThicknessAnimation(new Thickness(0), TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                collapse.Completed += (_, _) =>
                {
                    HistoryEntriesPanel.Children.Remove(wrapper);
                    HistoryEntryRemoved?.Invoke(entry);
                };
                wrapper.BeginAnimation(HeightProperty, collapse);
            };
            card.BeginAnimation(OpacityProperty, outlineFade);
        };
        contentHost.BeginAnimation(OpacityProperty, contentFade);
    }

    private void SetSelectedSpeed(double speed)
    {
        if (_selectedClip is not { } clip || clip.Speed == speed || _restoringHistory) return;
        RecordCurrentStateForUndo();

        var playingClip = _playbackItem ?? ClipAt(_editedPlayhead);
        double sourceTime = _isPlaying && _activeClip != null ? _activeClip.Position.TotalSeconds : playingClip.SourceTime(_editedPlayhead);
        clip.Speed = speed;
        RecalculateClipStarts();
        ClearLastSteppedFrame();
        _editedPlayhead = playingClip.EditedTime(sourceTime);
        UpdateTrimVisuals();
        QueueVisibleThumbnails();
        if (clip == _playbackItem) SeekPreview(_editedPlayhead);
        UpdateFrameStepButtons();
    }

    private void OnAudioVolumeReadoutClick(object sender, RoutedEventArgs e)
    {
        if (_clips.Count == 0) return;
        AudioVolumeReadoutButton.Visibility = Visibility.Collapsed;
        AudioVolumeTextBox.Text = $"{Math.Round(AudioVolumeSlider.Value):0}";
        AudioVolumeEditHost.Visibility = Visibility.Visible;
        AudioVolumeTextBox.Focus();
        AudioVolumeTextBox.SelectAll();
    }

    private void OnAudioVolumePreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text) || !IsAllAsciiDigits(e.Text))
        {
            e.Handled = true;
            return;
        }
        string proposed = ProposedVolumeText(e.Text);
        if (!TryReadWholeVolume(proposed, out _))
            e.Handled = true;
    }

    private void OnAudioVolumeTextBoxPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(DataFormats.Text))
        {
            e.CancelCommand();
            return;
        }
        string pasted = e.DataObject.GetData(DataFormats.Text) as string ?? "";
        if (string.IsNullOrEmpty(pasted) || !IsAllAsciiDigits(pasted) ||
            !TryReadWholeVolume(ProposedVolumeText(pasted), out _))
        {
            e.CancelCommand();
        }
    }

    private string ProposedVolumeText(string insert)
    {
        string current = AudioVolumeTextBox.Text;
        int start = AudioVolumeTextBox.SelectionStart;
        int length = AudioVolumeTextBox.SelectionLength;
        return current.Remove(start, length).Insert(start, insert);
    }

    private static bool IsAllAsciiDigits(string text)
    {
        foreach (char ch in text)
            if (ch is < '0' or > '9') return false;
        return true;
    }

    private static bool TryReadWholeVolume(string text, out int value)
    {
        value = 0;
        if (string.IsNullOrEmpty(text) || !IsAllAsciiDigits(text)) return false;
        return int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value)
            && value >= 0 && value <= 100;
    }

    private void OnWindowPreviewMouseDownForVolumeEdit(object sender, MouseButtonEventArgs e)
    {
        if (AudioVolumeEditHost.Visibility != Visibility.Visible) return;
        if (IsInsideElement(e.OriginalSource as DependencyObject, AudioVolumeEditHost)) return;
        // Commit valid text (or restore previous value) WITHOUT consuming the click, so the clicked control acts normally.
        CommitAudioVolumeEdit();
    }

    private void OnAudioVolumeTextBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitAudioVolumeEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelAudioVolumeEdit();
            e.Handled = true;
        }
    }

    private void OnAudioVolumeTextBoxLostFocus(object sender, RoutedEventArgs e) => CommitAudioVolumeEdit();

    public void CommitAudioVolumeEdit()
    {
        if (AudioVolumeEditHost.Visibility != Visibility.Visible) return;
        string text = AudioVolumeTextBox.Text;
        AudioVolumeReadoutButton.Visibility = Visibility.Visible;
        AudioVolumeEditHost.Visibility = Visibility.Collapsed;
        if (TryReadWholeVolume(text, out int volume) && _clips.Count > 0)
        {
            AudioVolumeSlider.Value = volume;
            AudioVolumeText.Text = $"{volume}%";
            AudioVolumeCommitted?.Invoke(volume);
        }
        else
        {
            AudioVolumeText.Text = $"{Math.Round(AudioVolumeSlider.Value):0}%";
        }
    }

    private static bool TryReadInlineNumber(string text, double min, double max, out double value, int decimalPlaces = 2)
    {
        const System.Globalization.NumberStyles style = System.Globalization.NumberStyles.AllowLeadingSign
            | System.Globalization.NumberStyles.AllowDecimalPoint;
        text = text.Trim();
        bool valid = (double.TryParse(text, style, System.Globalization.CultureInfo.CurrentCulture, out value) ||
            double.TryParse(text, style, System.Globalization.CultureInfo.InvariantCulture, out value)) &&
            value >= min && value <= max;
        if (valid) value = Math.Round(value, decimalPlaces);
        return valid;
    }

    public void CancelAudioVolumeEdit()
    {
        if (AudioVolumeEditHost.Visibility != Visibility.Visible) return;
        AudioVolumeEditHost.Visibility = Visibility.Collapsed;
        AudioVolumeReadoutButton.Visibility = Visibility.Visible;
        AudioVolumeCanceled?.Invoke(this, EventArgs.Empty);
    }

    // -------------------------------------------------------------------
    // Loading Indicator Horizontal Alignment
    // -------------------------------------------------------------------
    /// <summary>
    /// Aligns the horizontal center of the timeline three-dot loader with the horizontal center
    /// of the main playback area's loader while keeping both vertically centered in their own areas.
    /// </summary>
    public void AlignTimelineLoadingDots()
    {
        if (WindowState == WindowState.Minimized || !EmptyStateLayer.IsVisible || !EmptyTimelineLayer.IsVisible) return;
        if (EmptyStateLayer.ActualWidth <= 0 || EmptyTimelineLayer.ActualWidth <= 0) return;

        Point previewCenter = EmptyStateLayer.TranslatePoint(
            new Point(EmptyStateLayer.ActualWidth / 2.0, EmptyStateLayer.ActualHeight / 2.0),
            RootLayout);
        Point timelineCenter = EmptyTimelineLayer.TranslatePoint(
            new Point(EmptyTimelineLayer.ActualWidth / 2.0, EmptyTimelineLayer.ActualHeight / 2.0),
            RootLayout);

        double dx = previewCenter.X - timelineCenter.X;
        if (Math.Abs(EmptyTimelineLoadingDotsTransform.X - dx) > 0.01)
            EmptyTimelineLoadingDotsTransform.X = dx;
        if (Math.Abs(EmptyTimelinePlaceholderTransform.X - dx) > 0.01)
            EmptyTimelinePlaceholderTransform.X = dx;
    }

    // -------------------------------------------------------------------
    // Three-Dot Pop-up Menu & Nested Appearance Panel
    // -------------------------------------------------------------------
    private void OnMainMenuButtonClick(object sender, RoutedEventArgs e)
    {
        if (MainMenuPopupOverlay.Visibility == Visibility.Visible && !_isClosingMainMenu)
            CloseMainMenu(animate: true);
        else
            OpenMainMenu();
    }

    public void OpenMainMenu()
    {
        _isClosingMainMenu = false;
        _isAppearanceSubmenuOpen = false;
        _isHistorySubmenuOpen = false;
        AppearanceSubmenuCard.Visibility = Visibility.Collapsed;
        AppearanceSubmenuCard.Opacity = 0.0;
        HistorySubmenuCard.Visibility = Visibility.Collapsed;
        HistorySubmenuCard.Opacity = 0.0;

        SyncMenuHistoryAndAppearance();
        PositionMainMenu();
        StartHistoryTimestampTimer();

        MainMenuPopupOverlay.Visibility = Visibility.Visible;
        MainMenuCard.BeginAnimation(OpacityProperty, null);
        MainMenuCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        MainMenuCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        MainMenuCard.Opacity = 0.0;
        MainMenuCardScale.ScaleX = 0.94;
        MainMenuCardScale.ScaleY = 0.94;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        MainMenuCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
        MainMenuCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        MainMenuCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
    }

    public void CloseMainMenu(bool animate = true)
    {
        if (_isClosingMainMenu || MainMenuPopupOverlay.Visibility != Visibility.Visible) return;
        _isAppearanceSubmenuOpen = false;
        StopHistoryTimestampTimer();

        if (!animate)
        {
            MainMenuCard.BeginAnimation(OpacityProperty, null);
            MainMenuCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            MainMenuCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            AppearanceSubmenuCard.BeginAnimation(OpacityProperty, null);
            AppearanceSubmenuCard.Visibility = Visibility.Collapsed;
            HistorySubmenuCard.BeginAnimation(OpacityProperty, null);
            HistorySubmenuCard.Visibility = Visibility.Collapsed;
            MainMenuPopupOverlay.Visibility = Visibility.Collapsed;
            MainMenuCard.Opacity = 1.0;
            MainMenuCardScale.ScaleX = 1.0;
            MainMenuCardScale.ScaleY = 1.0;
            return;
        }

        _isClosingMainMenu = true;
        _isHistorySubmenuOpen = false;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(MainMenuCard.Opacity, 0.0, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            _isClosingMainMenu = false;
            MainMenuPopupOverlay.Visibility = Visibility.Collapsed;
            AppearanceSubmenuCard.Visibility = Visibility.Collapsed;
            HistorySubmenuCard.Visibility = Visibility.Collapsed;
            MainMenuCard.BeginAnimation(OpacityProperty, null);
            MainMenuCard.Opacity = 1.0;
            MainMenuCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            MainMenuCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            MainMenuCardScale.ScaleX = 1.0;
            MainMenuCardScale.ScaleY = 1.0;
        };
        MainMenuCard.BeginAnimation(OpacityProperty, fade);
        MainMenuCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
        MainMenuCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
        if (AppearanceSubmenuCard.Visibility == Visibility.Visible)
            AppearanceSubmenuCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(100)) { EasingFunction = ease });
    }

    private void PositionMainMenu()
    {
        if (ThemeToggleButton == null || RootLayout == null) return;
        Point pt = ThemeToggleButton.TranslatePoint(new Point(0, ThemeToggleButton.ActualHeight + 6), RootLayout);
        double menuLeft = Math.Max(12, pt.X);
        Canvas.SetLeft(MainMenuCard, menuLeft);
        Canvas.SetTop(MainMenuCard, pt.Y);

        double preferredSubLeft = menuLeft + 284;
        double maxSubLeftApp = Math.Max(12, RootLayout.ActualWidth - 148 - 12);
        Canvas.SetLeft(AppearanceSubmenuCard, Math.Min(preferredSubLeft, maxSubLeftApp));
        Canvas.SetTop(AppearanceSubmenuCard, pt.Y + 34);

        // Keep History panel within the window when there is insufficient room on the right
        double maxSubLeftHist = Math.Max(12, RootLayout.ActualWidth - 306 - 12);
        Canvas.SetLeft(HistorySubmenuCard, Math.Min(preferredSubLeft, maxSubLeftHist));
        Canvas.SetTop(HistorySubmenuCard, pt.Y);
    }

    private void SyncMenuHistoryAndAppearance()
    {
        if (MenuUndoButton != null) MenuUndoButton.IsEnabled = CanUndo;
        if (MenuRedoButton != null) MenuRedoButton.IsEnabled = CanRedo;
        MenuSaveFrameButton.IsEnabled = CanCaptureVideoFrame;
        MenuConvertClipClipGoButton.IsEnabled = _selectedClip != null;

        var mode = (Application.Current as App)?.CurrentAppearance ?? AppearancePreference.System;
        if (AppearanceSystemCheck != null) AppearanceSystemCheck.Visibility = mode == AppearancePreference.System ? Visibility.Visible : Visibility.Collapsed;
        if (AppearanceDarkCheck != null) AppearanceDarkCheck.Visibility = mode == AppearancePreference.Dark ? Visibility.Visible : Visibility.Collapsed;
        if (AppearanceLightCheck != null) AppearanceLightCheck.Visibility = mode == AppearancePreference.Light ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnMainMenuBackdropClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseMainMenu(animate: true);
    }

    private void OnMenuAppearanceClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        SetAppearanceSubmenuOpen(!_isAppearanceSubmenuOpen, animate: true);
    }

    public void SetAppearanceSubmenuOpen(bool open, bool animate = true)
    {
        _isAppearanceSubmenuOpen = open;
        if (open)
        {
            _isHistorySubmenuOpen = false;
            HistorySubmenuCard.Visibility = Visibility.Collapsed;
        }
        SyncMenuHistoryAndAppearance();
        PositionMainMenu();

        if (!animate)
        {
            AppearanceSubmenuCard.BeginAnimation(OpacityProperty, null);
            AppearanceSubmenuTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            AppearanceSubmenuCard.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            AppearanceSubmenuCard.Opacity = open ? 1.0 : 0.0;
            AppearanceSubmenuTranslate.X = 0;
            return;
        }

        var ease = new CubicEase { EasingMode = open ? EasingMode.EaseOut : EasingMode.EaseIn };
        if (open)
        {
            AppearanceSubmenuCard.Visibility = Visibility.Visible;
            AppearanceSubmenuCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            AppearanceSubmenuTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-6.0, 0.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        }
        else
        {
            var fade = new DoubleAnimation(AppearanceSubmenuCard.Opacity, 0.0, TimeSpan.FromMilliseconds(110)) { EasingFunction = ease };
            fade.Completed += (_, _) =>
            {
                if (!_isAppearanceSubmenuOpen)
                    AppearanceSubmenuCard.Visibility = Visibility.Collapsed;
            };
            AppearanceSubmenuCard.BeginAnimation(OpacityProperty, fade);
        }
    }

    private void OnAppearanceSystemClick(object sender, RoutedEventArgs e) => ApplyAppearanceChoice(AppearancePreference.System);
    private void OnAppearanceDarkClick(object sender, RoutedEventArgs e) => ApplyAppearanceChoice(AppearancePreference.Dark);
    private void OnAppearanceLightClick(object sender, RoutedEventArgs e) => ApplyAppearanceChoice(AppearancePreference.Light);

    private void ApplyAppearanceChoice(AppearancePreference pref)
    {
        if (Application.Current is App app)
            app.SetAppearancePreference(pref);
        SyncMenuHistoryAndAppearance();
        UpdateThemeToggleLabel();
    }

    private void OnMenuUndoClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        Undo();
        SyncMenuHistoryAndAppearance();
        CloseMainMenu(animate: true);
    }

    private void OnMenuRedoClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        Redo();
        SyncMenuHistoryAndAppearance();
        CloseMainMenu(animate: true);
    }

    private void OnMenuSaveFrameClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        CloseMainMenu(animate: false);
        OpenSaveFrameModal();
    }

    private void OnMenuConvertClipClipGoClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        CloseMainMenu(animate: false);
        if (_selectedClip is not { } selected) return;

        string? exePath = ClipClipGoLauncher.FindExecutable();
        if (exePath == null)
        {
            try
            {
                ClipClipGoLauncher.OpenReleasesPage();
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
                SetPreviewStatus($"ClipClipGO is not installed. Visit {ClipClipGoLauncher.ReleasesUrl}");
            }
            return;
        }

        try
        {
            ClipClipGoLauncher.Launch(exePath, selected.OriginalSource.LocalPath);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            SetPreviewStatus($"Could not launch ClipClipGO: {error.Message}");
        }
    }

    // -------------------------------------------------------------------
    // Save Video Frame Modal Dialog
    // -------------------------------------------------------------------
    public async void OpenSaveFrameModal()
    {
        if (!CanCaptureVideoFrame || IsSaveFrameModalOpen || _frameCaptureJob != null) return;
        using var job = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        _frameCaptureJob = job;
        try
        {
            // Capture before Pause changes the Adjust overlay or the native renderer advances.
            var capture = CaptureVideoFrameAsync(job.Token);
            if (_isPlaying) SetPreviewPlaying(false, capturePosition: true);
            ShowSaveFrameModal();
            BitmapSource frame = await capture;
            if (_frameCaptureJob == job && IsSaveFrameModalOpen && !_isClosingSaveFrameModal)
            {
                _capturedVideoFrame = frame;
                CapturedPhotoPreview.Source = frame;
                PositionCapturedPhotoPreview();
                CapturedPhotoLayer.Visibility = Visibility.Visible;
                SaveFrameConfirmButton.IsEnabled = true;
            }
        }
        catch (OperationCanceledException) when (_frameCaptureJob != job) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
            or NotSupportedException or FormatException or OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            if (_frameCaptureJob == job)
            {
                CloseSaveFrameModal(animate: false);
                SetPreviewStatus("Couldn’t capture the current video frame.");
            }
        }
        finally
        {
            if (_frameCaptureJob == job) _frameCaptureJob = null;
        }
    }

    private void ShowSaveFrameModal()
    {
        _isClosingSaveFrameModal = false;
        SaveFrameConfirmButton.IsEnabled = false;

        if (!_userEditedSaveFrameFileName)
        {
            _saveFrameBaseFileName = $"{Path.GetFileNameWithoutExtension(_playbackItem!.OriginalSource.LocalPath)}_Frame";
        }

        UpdateSaveFrameFilenameDisplay();
        SaveFrameModalOverlay.BeginAnimation(OpacityProperty, null);
        SaveFrameModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        SaveFrameModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        SaveFrameModalOverlay.Opacity = 0.0;
        SaveFrameModalCardScale.ScaleX = 0.94;
        SaveFrameModalCardScale.ScaleY = 0.94;
        SaveFrameModalOverlay.Visibility = Visibility.Visible;
        SaveFrameCancelButton.Focus();
        SaveFrameModalOverlay.UpdateLayout();
        UpdateSaveFrameFormatIndicator(animate: false);

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        SaveFrameModalOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        SaveFrameModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        SaveFrameModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    public void CloseSaveFrameModal(bool animate = true)
    {
        if (_isSavingVideoFrame || _isClosingSaveFrameModal || SaveFrameModalOverlay.Visibility != Visibility.Visible) return;
        _frameCaptureJob?.Cancel();
        _frameCaptureJob = null;
        CommitSaveFrameFilenameEdit();

        if (!animate)
        {
            ClearCapturedPhoto();
            SaveFrameModalOverlay.BeginAnimation(OpacityProperty, null);
            SaveFrameModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            SaveFrameModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            SaveFrameModalOverlay.Visibility = Visibility.Collapsed;
            SaveFrameModalOverlay.Opacity = 1.0;
            SaveFrameModalCardScale.ScaleX = 1.0;
            SaveFrameModalCardScale.ScaleY = 1.0;
            return;
        }

        _isClosingSaveFrameModal = true;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fadeOut = new DoubleAnimation(SaveFrameModalOverlay.Opacity, 0.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
        fadeOut.Completed += (_, _) =>
        {
            ClearCapturedPhoto();
            _isClosingSaveFrameModal = false;
            SaveFrameModalOverlay.Visibility = Visibility.Collapsed;
            SaveFrameModalOverlay.BeginAnimation(OpacityProperty, null);
            SaveFrameModalOverlay.Opacity = 1.0;
            SaveFrameModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            SaveFrameModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            SaveFrameModalCardScale.ScaleX = 1.0;
            SaveFrameModalCardScale.ScaleY = 1.0;
        };
        SaveFrameModalOverlay.BeginAnimation(OpacityProperty, fadeOut);
        SaveFrameModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        SaveFrameModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
    }

    private void OnSaveFrameBackdropClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseSaveFrameModal(animate: true);
    }

    private void OnSaveFrameCardClick(object sender, MouseButtonEventArgs e) => e.Handled = true;
    private void OnSaveFrameCancelClick(object sender, RoutedEventArgs e) => CloseSaveFrameModal(animate: true);

    private void PositionCapturedPhotoPreview()
    {
        if (_capturedVideoFrame == null) return;
        Rect bounds = CropOutputBounds(CurrentCrop);
        CapturedPhotoPreview.Width = bounds.Width;
        CapturedPhotoPreview.Height = bounds.Height;
        Canvas.SetLeft(CapturedPhotoPreview, bounds.X);
        Canvas.SetTop(CapturedPhotoPreview, bounds.Y);
    }

    private void ClearCapturedPhoto()
    {
        _capturedVideoFrame = null;
        CapturedPhotoPreview.Source = null;
        CapturedPhotoLayer.Visibility = Visibility.Collapsed;
    }

    private async void OnSaveFrameSaveClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_capturedVideoFrame is not { } frame || _isSavingVideoFrame || _isClosingSaveFrameModal) return;
        CommitSaveFrameFilenameEdit();
        string name = _saveFrameBaseFileName;
        string format = SaveFrameFormat;
        string extension = format.ToLowerInvariant();
        bool saved = false;
        _isSavingVideoFrame = true;
        SaveFrameConfirmButton.IsEnabled = false;
        try
        {
            var picker = new SaveFileDialog
            {
                Title = "Save video frame", FileName = $"{name}.{extension}",
                DefaultExt = "." + extension, Filter = $"{format} image (*.{extension})|*.{extension}",
                AddExtension = true, OverwritePrompt = true
            };
            if (picker.ShowDialog(this) != true) return;
            string chosenExtension = Path.GetExtension(picker.FileName);
            if (!chosenExtension.Equals("." + extension, StringComparison.OrdinalIgnoreCase)
                && !(extension == "jpg" && chosenExtension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)))
                throw new IOException($"Choose a filename ending in .{extension} for this format.");

            string path = picker.FileName;
            await Task.Run(() => WriteFramePhoto(frame, path, extension == "png"));
            saved = true;
            RecordSuccessfulSave(path);
            if (SaveFrameCommand?.CanExecute(null) == true)
                SaveFrameCommand.Execute(null);
            SaveFrameRequested?.Invoke(name, format);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            MessageBox.Show(this, $"Couldn’t save the photo. {error.Message}", "Save Video Frame",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _isSavingVideoFrame = false;
            SaveFrameConfirmButton.IsEnabled = true;
            if (saved) CloseSaveFrameModal(animate: true);
        }
    }

    private async Task<BitmapSource> CaptureVideoFrameAsync(CancellationToken token)
    {
        string grade = AdjustmentFilters.Build(AdjustValues);
        if (grade.Length > 0 && (_displayedAdjustment?.Filter != grade || AdjustedPreviewImage.Source == null))
        {
            // When the grade is pending, process the actual presented native frame instead of seeking a decoder.
            var media = _activeClip!.View;
            var bounds = UniformImageBounds(media.ActualWidth, media.ActualHeight, SourceCropAspect);
            BitmapSource native;
            double opacity = media.Opacity;
            try
            {
                media.Opacity = 1;
                native = CapturePhotoSurface(media, bounds);
            }
            finally { media.Opacity = opacity; }
            string graph = CropGeometry.Compose(grade, CurrentCrop);
            string look = FilterLooks.Build(SelectedFilter, CommittedFilterIntensity);
            if (look.Length > 0) graph += "," + look;
            return await Task.Run(async () =>
            {
                var encoder = new BmpBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(native, PixelFormats.Bgr24, null, 0)));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                byte[] pixels = await ExportTools.RenderCapturedPhotoAsync(stream.ToArray(), graph, token).ConfigureAwait(false);
                return DecodePreviewBitmap(pixels);
            }, token);
        }

        try
        {
            UpdateCropPreviewEffect(showRetainedFrame: true);
            return CapturePhotoSurface(PreviewFilterHost, CropOutputBounds(CurrentCrop));
        }
        finally { UpdateCropPreviewEffect(); }
    }

    private static BitmapSource CapturePhotoSurface(FrameworkElement surface, Rect bounds)
    {
        var dpi = VisualTreeHelper.GetDpi(surface);
        int width = Math.Max(1, (int)Math.Round(bounds.Width * dpi.DpiScaleX));
        int height = Math.Max(1, (int)Math.Round(bounds.Height * dpi.DpiScaleY));
        var brush = new VisualBrush(surface)
        {
            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds, Stretch = Stretch.Fill
        };
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
            drawing.DrawRectangle(brush, null, new Rect(0, 0, width, height));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static void WriteFramePhoto(BitmapSource frame, string path, bool png)
    {
        var encoder = png ? (BitmapEncoder)new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 95 };
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(frame, PixelFormats.Bgr24, null, 0)));
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, $".revice-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = File.Open(temporary, FileMode.CreateNew, FileAccess.Write))
                encoder.Save(stream);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    private void OnSaveFrameFormatChecked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton rb || rb.Tag is not string tagStr || !int.TryParse(tagStr, out int index))
            return;
        _selectedSaveFrameFormatIndex = index;
        UpdateSaveFrameFilenameDisplay();
        if (_isLoaded && SaveFrameModalOverlay.Visibility == Visibility.Visible)
            UpdateSaveFrameFormatIndicator(animate: true);
    }

    private void OnSaveFrameFormatGridSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (SaveFrameModalOverlay.Visibility == Visibility.Visible)
            UpdateSaveFrameFormatIndicator(animate: false);
    }

    public void UpdateSaveFrameFormatIndicator(bool animate) =>
        SlideIndicator(SaveFrameFormatGrid, SaveFrameFormatIndicator, SaveFrameFormatIndicatorTransform, _selectedSaveFrameFormatIndex, 2, animate);

    private void OnSaveFrameFilenameLinkClick(object sender, RoutedEventArgs e)
    {
        SaveFrameFilenameLink.Visibility = Visibility.Collapsed;
        SaveFrameFilenameTextBox.Text = _saveFrameBaseFileName;
        SaveFrameFilenameTextBox.Visibility = Visibility.Visible;
        SaveFrameFilenameTextBox.Focus();
        SaveFrameFilenameTextBox.SelectAll();
    }

    private void OnSaveFrameFilenameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitSaveFrameFilenameEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            SaveFrameFilenameTextBox.Visibility = Visibility.Collapsed;
            SaveFrameFilenameLink.Visibility = Visibility.Visible;
            e.Handled = true;
        }
    }

    private void OnSaveFrameFilenameLostFocus(object sender, RoutedEventArgs e) => CommitSaveFrameFilenameEdit();

    private void CommitSaveFrameFilenameEdit()
    {
        if (SaveFrameFilenameTextBox.Visibility != Visibility.Visible) return;
        string trimmed = SaveFrameFilenameTextBox.Text.Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            string name = Path.GetFileName(trimmed);
            if (Path.GetExtension(name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png")
                name = Path.GetFileNameWithoutExtension(name);
            if (!string.IsNullOrWhiteSpace(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
            {
                _saveFrameBaseFileName = name;
                _userEditedSaveFrameFileName = true;
            }
        }
        SaveFrameFilenameTextBox.Visibility = Visibility.Collapsed;
        UpdateSaveFrameFilenameDisplay();
        SaveFrameFilenameLink.Visibility = Visibility.Visible;
    }

    private void UpdateSaveFrameFilenameDisplay()
    {
        if (SaveFrameFilenameLink == null) return;
        SaveFrameFilenameLink.Content = $"{_saveFrameBaseFileName}.{SaveFrameFormat.ToLowerInvariant()}";
    }
}
