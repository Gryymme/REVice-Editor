using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using REViceEditor.Export;

namespace REViceEditor;

public partial class MainWindow
{
    public enum ContextMenuKind
    {
        None,
        General,
        HistoryEntry,
        Timeline,
        AdjustTool,
        FilterTool,
        CropTransformTool,
        CropPresetTool,
        CropActionTool
    }

    private sealed record ContextMenuEntry(
        string Label,
        string? IconGlyph,
        bool IsEnabled,
        Action Execute,
        UIElement? CustomIcon = null,
        bool IsSeparator = false);

    private static readonly ContextMenuEntry MenuSeparator = new("", null, false, static () => { }, IsSeparator: true);

    private bool _isClosingContextMenu;
    private bool _isClosingCustomValueModal;
    private ContextMenuKind _activeContextMenuKind;
    private bool _suppressNextRightClickUp;

    // Active target for "Set a Custom Value" modal
    private ContextMenuKind _customValueKind;
    private string _customValueToolName = "";
    private double _customValueMin;
    private double _customValueMax;
    private double _customValueDefault;

    public bool IsContextMenuOpen => ContextMenuOverlay.Visibility == Visibility.Visible;
    public ContextMenuKind ActiveContextMenuKind => _activeContextMenuKind;
    public bool IsCustomValueModalOpen => CustomValueModalOverlay.Visibility == Visibility.Visible;

    private void OnWindowPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        _suppressNextRightClickUp = false;

        // Leave native context menus untouched inside editable text boxes.
        if (FindAncestor<TextBoxBase>(e.OriginalSource as DependencyObject) != null)
            return;

        // Clicking outside an open context menu dismisses it with the closing animation.
        if (ContextMenuOverlay.Visibility == Visibility.Visible &&
            FindAncestorByName(e.OriginalSource as DependencyObject, "ContextMenuCard") == null)
        {
            CloseContextMenu(animate: true);
            _suppressNextRightClickUp = true;
            e.Handled = true;
            return;
        }

        // Prevent action-only eligible tool buttons (Mirror Video, Rotate) from firing Click on right press.
        if (IsEligibleToolControl(e.OriginalSource as DependencyObject, out _, out _, out _))
        {
            e.Handled = true;
        }
    }

    private void OnWindowPreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_suppressNextRightClickUp)
        {
            _suppressNextRightClickUp = false;
            e.Handled = true;
            return;
        }

        if (FindAncestor<TextBoxBase>(e.OriginalSource as DependencyObject) != null)
            return;

        // Don't open new right-click menus while any modal overlay is active.
        if (ExportProgressModalOverlay.Visibility == Visibility.Visible ||
            SaveVideoModalOverlay.Visibility == Visibility.Visible ||
            SaveFrameModalOverlay.Visibility == Visibility.Visible ||
            AdjustSpeedModalOverlay.Visibility == Visibility.Visible ||
            CustomCropModalOverlay.Visibility == Visibility.Visible ||
            CustomValueModalOverlay.Visibility == Visibility.Visible ||
            AddVideoModalOverlay.Visibility == Visibility.Visible ||
            CancelConfirmOverlay.Visibility == Visibility.Visible ||
            OpenConfirmOverlay.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            return;
        }

        var source = e.OriginalSource as DependencyObject;
        Point pt = e.GetPosition(RootLayout);

        // 1. History Entry Card (when three-dot menu & History panel are open)
        if (MainMenuPopupOverlay.Visibility == Visibility.Visible)
        {
            if (FindHistoryEntryVisual(source) is { } histVisual)
            {
                ShowHistoryContextMenu(histVisual, pt);
                e.Handled = true;
                return;
            }
            // Right-clicking anywhere else inside the open main menu opens no menu.
            e.Handled = true;
            return;
        }

        // 2. Video Timeline Filmstrip (Video tab, clip loaded)
        // Must run BEFORE ButtonBase suppression because PlayheadSlider (Panel.ZIndex=3) covers the full
        // filmstrip and its invisible track segments are RepeatButtons (a ButtonBase subclass).
        // Checking TimelineHost + visible FilmstripWell/TimelineScrollViewer bounds keeps toolbar buttons
        // excluded while routing the scrubber, track RepeatButtons, thumbnails, dimming masks, and
        // placeholder areas through this single timeline menu path.
        if (_activeVisiblePanelIndex == 0 && _clips.Count > 0 && IsInsideElement(source, TimelineHost))
        {
            Point filmPt = e.GetPosition(FilmstripWell);
            Point scrollPt = e.GetPosition(TimelineScrollViewer);
            bool inFilmstrip = filmPt.X >= 0 && filmPt.X <= FilmstripWell.ActualWidth &&
                filmPt.Y >= 0 && filmPt.Y <= FilmstripWell.ActualHeight &&
                scrollPt.X >= 0 && scrollPt.X <= TimelineScrollViewer.ViewportWidth &&
                scrollPt.Y >= 0 && scrollPt.Y <= TimelineScrollViewer.ViewportHeight;
            bool onScrubber = IsInsideElement(source, PlayheadSlider) &&
                scrollPt.X >= 0 && scrollPt.X <= TimelineScrollViewer.ViewportWidth &&
                scrollPt.Y >= 0 && scrollPt.Y <= TimelineScrollViewer.ViewportHeight;
            if (inFilmstrip || onScrubber)
            {
                // Resolve clip and exact source timestamp BEFORE SelectClip (which can shift/expand the strip).
                double x = filmPt.X;
                var clip = StripAt(x);
                double sourceTime = Math.Clamp(
                    clip.ShownStart + (x - clip.StripLeft) / SourceStripScale(clip),
                    0,
                    clip.Duration);
                SelectClip(clip);
                SeekPreview(clip.EditedTime(sourceTime));
                ShowTimelineContextMenu(pt, clip, sourceTime);
                e.Handled = true;
                return;
            }
        }

        // 3. Never open General menu on actual buttons (except eligible Adjust/Filters/Crop tool buttons)
        //    or on disabled-button *CursorHost wrapper borders.
        var hitButton = FindAncestor<ButtonBase>(source);
        if ((hitButton != null && !IsEligibleToolControl(source, out _, out _, out _)) ||
            FindAncestorByNameSuffix(source, "CursorHost") != null)
        {
            e.Handled = true;
            return;
        }

        // 4. Eligible Adjust / Filters / Crop tool button
        if (IsEligibleToolControl(source, out var kind, out var toolName, out var control))
        {
            if (control is RadioButton rb && rb.IsChecked != true)
            {
                // Right-clicking CUSTOM preset should select it without auto-opening the modal.
                if (kind == ContextMenuKind.CropPresetTool && toolName == "CUSTOM")
                    SelectCropPresetWithoutModal(rb);
                else
                    rb.IsChecked = true;
            }
            ShowToolContextMenu(kind, toolName, pt);
            e.Handled = true;
            return;
        }

        // 5. Suppress General menu over remaining Sliders or ComboBoxes.
        if (FindAncestor<Slider>(source) != null ||
            FindAncestor<ComboBox>(source) != null)
        {
            e.Handled = true;
            return;
        }

        // 5. General menu (video preview or non-button area without a dedicated menu)
        ShowGeneralContextMenu(pt);
        e.Handled = true;
    }

    private void SelectCropPresetWithoutModal(RadioButton rb)
    {
        if (rb.Tag is string name && _playbackItem is { } clip && !string.Equals(clip.Crop.Preset, name, StringComparison.Ordinal))
        {
            rb.IsChecked = true;
        }
    }

    private bool IsEligibleToolControl(DependencyObject? source, out ContextMenuKind kind, out string toolName, out FrameworkElement? control)
    {
        kind = ContextMenuKind.None;
        toolName = "";
        control = null;

        var btn = FindAncestor<ButtonBase>(source);
        if (btn == null || !btn.IsEnabled) return false;

        if (_activeVisiblePanelIndex == 2 && IsDescendantOf(btn, AdjustButtonsRow) && btn is RadioButton adjRb && adjRb.Tag is string adjName)
        {
            kind = ContextMenuKind.AdjustTool;
            toolName = adjName;
            control = adjRb;
            return true;
        }

        if (_activeVisiblePanelIndex == 3 && IsDescendantOf(btn, FilterThumbnailsRow) && btn is RadioButton fltRb && fltRb.Tag is string fltName)
        {
            kind = ContextMenuKind.FilterTool;
            toolName = fltName;
            control = fltRb;
            return true;
        }

        if (_activeVisiblePanelIndex == 4)
        {
            if (IsDescendantOf(btn, CropTransformButtonsRow))
            {
                if (btn is RadioButton trRb && trRb.Tag is string trName)
                {
                    kind = ContextMenuKind.CropTransformTool;
                    toolName = trName;
                    control = trRb;
                    return true;
                }
                if (btn is Button actionBtn && (actionBtn.Name == "CropMirrorVideoButton" || actionBtn.Name == "CropRotateVideoButton"))
                {
                    kind = ContextMenuKind.CropActionTool;
                    toolName = actionBtn.Name == "CropMirrorVideoButton" ? "MIRROR VIDEO" : "ROTATE";
                    control = actionBtn;
                    return true;
                }
                // Excluded: Crop/Rotate group switch button and Reset button -> no menu.
                return false;
            }
            if (IsDescendantOf(btn, CropPresetsRow) && btn is RadioButton presetRb && presetRb.Tag is string presetName)
            {
                kind = ContextMenuKind.CropPresetTool;
                toolName = presetName;
                control = presetRb;
                return true;
            }
        }

        return false;
    }

    // -------------------------------------------------------------------
    // Menu builders
    // -------------------------------------------------------------------
    private void ShowHistoryContextMenu(HistoryEntryVisual visual, Point pointerInRoot)
    {
        var entry = visual.Entry;
        var items = new List<ContextMenuEntry>
        {
            new("Open", "\uE8E5", true, () => OpenHistoryEntry(entry, inExplorer: false)),
            new("Open File Location", "\uE8DA", true, () => OpenHistoryEntry(entry, inExplorer: true)),
            MenuSeparator,
            new("Convert File", null, true, LaunchClipClipGoOrFallback, CustomIcon: CreateClipClipGoChevronsIcon()),
            MenuSeparator,
            new("Clear from List", "\uE74D", true, () =>
                AnimateRemoveHistoryEntry(entry, visual.Wrapper, visual.Card, visual.ContentHost, visual.Blur, visual.RemoveButton))
        };
        OpenContextMenu(ContextMenuKind.HistoryEntry, items, pointerInRoot);
    }

    private void ShowGeneralContextMenu(Point pointerInRoot)
    {
        bool canPreviewZoom = HasPreviewMedia && !IsEmptyMode;
        var items = new List<ContextMenuEntry>
        {
            new("Open a Different File", "\uE8E5", !IsVideoLoading, () => OnOpenVideoClick(OpenVideoButton, new RoutedEventArgs())),
            MenuSeparator,
            new("Zoom-In", "\uE8A3", canPreviewZoom && _previewZoom < MaxPreviewZoom - 0.001, () => StepPreviewZoom(zoomIn: true)),
            new("Zoom-Out", "\uE71F", canPreviewZoom && IsPreviewZoomed, () => StepPreviewZoom(zoomIn: false)),
            MenuSeparator,
            new("Undo Changes", "\uE7A7", CanUndo, () => Undo()),
            new("Redo Changes", "\uE7A6", CanRedo, () => Redo()),
            MenuSeparator,
            new("Save Video Frame as Photo", null, CanCaptureVideoFrame, OpenSaveFrameModal, CustomIcon: CreateSaveFrameIcon())
        };
        OpenContextMenu(ContextMenuKind.General, items, pointerInRoot);
    }

    private void ShowTimelineContextMenu(Point pointerInRoot, TimelineClip? clickedClip = null, double? clickedSourceTime = null)
    {
        var clip = clickedClip ?? _selectedClip;
        bool hasClip = clip != null;
        double sourcePos = hasClip ? (clickedSourceTime ?? clip!.SourceTime(_editedPlayhead)) : 0;
        double gap = hasClip ? Math.Min(0.05, clip!.Duration) : 0.05;
        bool canTrimLeft = hasClip && sourcePos >= 0 && sourcePos < clip!.TrimEnd - gap && Math.Abs(sourcePos - clip.TrimStart) > 0.001;
        bool canTrimRight = hasClip && sourcePos <= clip!.Duration && sourcePos > clip!.TrimStart + gap && Math.Abs(sourcePos - clip.TrimEnd) > 0.001;
        bool canZoomOut = HasTimelineClips && _timelineZoom > MinZoom + 0.001;

        var items = new List<ContextMenuEntry>
        {
            new("Trim Left", null, canTrimLeft, () =>
            {
                if (_selectedClip == null) return;
                RecordCurrentStateForUndo();
                TrimSelected(start: true, clickedSourceTime ?? _selectedClip.SourceTime(_editedPlayhead));
            }, CustomIcon: CreateTrimEdgeIcon(left: true)),
            new("Trim Right", null, canTrimRight, () =>
            {
                if (_selectedClip == null) return;
                RecordCurrentStateForUndo();
                TrimSelected(start: false, clickedSourceTime ?? _selectedClip.SourceTime(_editedPlayhead));
            }, CustomIcon: CreateTrimEdgeIcon(left: false)),
            MenuSeparator,
            new("Previous Frame", null, CanStepFrame(-1), () => StepFrame(-1), CustomIcon: CreateChevronIcon(left: true)),
            new("Next Frame", null, CanStepFrame(1), () => StepFrame(1), CustomIcon: CreateChevronIcon(left: false)),
            MenuSeparator,
            new("Zoom-in", "\uE8A3", HasTimelineClips, () => SetTimelineZoom(_timelineZoom + ZoomStep)),
            new("Zoom-out", "\uE71F", canZoomOut, () => SetTimelineZoom(_timelineZoom - ZoomStep)),
            MenuSeparator,
            new("Undo Changes", "\uE7A7", CanUndo, () => Undo()),
            new("Redo Changes", "\uE7A6", CanRedo, () => Redo()),
            MenuSeparator,
            new("Change Video Speed", null, hasClip, OpenAdjustSpeedModal, CustomIcon: CreateSpeedometerMenuIcon()),
            new("Add a Video to the Right", "\uE710", !IsVideoLoading && _clips.Count > 0, OpenAddVideoModal),
            new("Remove Selected Video", "\uE74D", hasClip, () => OnRemoveVideoClick(RemoveVideoButton, new RoutedEventArgs()))
        };
        OpenContextMenu(ContextMenuKind.Timeline, items, pointerInRoot);
    }

    private void ShowToolContextMenu(ContextMenuKind kind, string toolName, Point pointerInRoot)
    {
        bool canSetCustom = kind switch
        {
            ContextMenuKind.AdjustTool => true,
            ContextMenuKind.FilterTool => !string.Equals(toolName, FilterLooks.Original, StringComparison.Ordinal),
            ContextMenuKind.CropTransformTool => true,
            ContextMenuKind.CropPresetTool => CanEditCrop,
            ContextMenuKind.CropActionTool => false,
            _ => false
        };

        var items = new List<ContextMenuEntry>
        {
            new("Set a Custom Value", "\uE70F", canSetCustom, () => OpenCustomValueForTool(kind, toolName)),
            MenuSeparator,
            new("Undo Changes", "\uE7A7", CanUndo, () => Undo()),
            new("Redo Changes", "\uE7A6", CanRedo, () => Redo()),
            MenuSeparator,
            new("Reset to Default", "\uE777", CanResetTool(kind, toolName), () => ResetSingleTool(kind, toolName))
        };
        OpenContextMenu(kind, items, pointerInRoot);
    }

    private bool CanResetTool(ContextMenuKind kind, string toolName) => kind switch
    {
        ContextMenuKind.AdjustTool => Math.Abs(AdjustValues.GetValueOrDefault(toolName)) > 0.001,
        ContextMenuKind.FilterTool => !string.Equals(toolName, FilterLooks.Original, StringComparison.Ordinal) &&
                                      Math.Abs(FilterIntensities.GetValueOrDefault(toolName, 100) - 100) > 0.001,
        ContextMenuKind.CropTransformTool => CanEditCrop && Math.Abs(GetCropTransformValue(toolName)) > 0.001,
        ContextMenuKind.CropPresetTool => CanEditCrop && CurrentCrop.Preset != "ORIGINAL",
        ContextMenuKind.CropActionTool => CanEditCrop && (toolName == "MIRROR VIDEO" ? CurrentCrop.Mirrored : CurrentCrop.QuarterTurns != 0),
        _ => false
    };

    private double GetCropTransformValue(string toolName) => toolName switch
    {
        "STRAIGHTEN" => CurrentCrop.Straighten,
        "VERTICAL" => CurrentCrop.Vertical,
        "HORIZONTAL" => CurrentCrop.Horizontal,
        _ => 0
    };

    private void ResetSingleTool(ContextMenuKind kind, string toolName)
    {
        if (_restoringHistory) return;
        switch (kind)
        {
            case ContextMenuKind.AdjustTool:
                if (Math.Abs(AdjustValues.GetValueOrDefault(toolName)) <= 0.001) return;
                RecordCurrentStateForUndo();
                AdjustValues[toolName] = 0;
                if (SelectedAdjust == toolName) SyncAdjustRuler();
                RefreshAdjustedPreview();
                break;

            case ContextMenuKind.FilterTool:
                if (string.Equals(toolName, FilterLooks.Original, StringComparison.Ordinal)) return;
                if (Math.Abs(FilterIntensities.GetValueOrDefault(toolName, 100) - 100) <= 0.001) return;
                RecordCurrentStateForUndo();
                FilterIntensities[toolName] = 100;
                if (SelectedFilter == toolName) SyncFilterControls();
                RefreshAdjustedPreview();
                break;

            case ContextMenuKind.CropTransformTool:
                if (!CanEditCrop) return;
                var updated = toolName switch
                {
                    "STRAIGHTEN" => CurrentCrop with { Straighten = 0 },
                    "VERTICAL" => CurrentCrop with { Vertical = 0 },
                    "HORIZONTAL" => CurrentCrop with { Horizontal = 0 },
                    _ => CurrentCrop
                };
                CommitCrop(updated, syncControls: true);
                break;

            case ContextMenuKind.CropPresetTool:
                ApplyCropPreset("ORIGINAL");
                break;

            case ContextMenuKind.CropActionTool:
                if (!CanEditCrop) return;
                var resetOrient = toolName == "MIRROR VIDEO"
                    ? CurrentCrop with { Mirrored = false }
                    : CurrentCrop with { QuarterTurns = 0 };
                CommitCrop(resetOrient, syncControls: true);
                break;
        }
    }

    private void LaunchClipClipGoOrFallback()
    {
        string? exePath = ClipClipGoLauncher.FindExecutable();
        if (exePath == null)
        {
            try { ClipClipGoLauncher.OpenReleasesPage(); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.IOException)
            {
                SetPreviewStatus($"ClipClipGO is not installed. Visit {ClipClipGoLauncher.ReleasesUrl}");
            }
            return;
        }
        try { ClipClipGoLauncher.Launch(exePath); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or System.IO.IOException)
        {
            SetPreviewStatus($"Could not launch ClipClipGO: {error.Message}");
        }
    }

    // -------------------------------------------------------------------
    // Open / Close / Edge-clamped positioning (reuses 3-dot animations)
    // -------------------------------------------------------------------
    private void OpenContextMenu(ContextMenuKind kind, List<ContextMenuEntry> items, Point pointerInRoot)
    {
        _activeContextMenuKind = kind;
        _isClosingContextMenu = false;
        ContextMenuItemsPanel.Children.Clear();

        foreach (var item in items)
        {
            if (item.IsSeparator)
            {
                var divider = new Border
                {
                    Height = 1,
                    Margin = new Thickness(10, 4, 10, 4),
                    IsHitTestVisible = false
                };
                divider.SetResourceReference(Border.BackgroundProperty, "Brush.FloatingPanelBorder");
                ContextMenuItemsPanel.Children.Add(divider);
                continue;
            }

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            UIElement iconEl;
            if (item.CustomIcon != null)
            {
                iconEl = item.CustomIcon;
            }
            else
            {
                var glyph = new TextBlock
                {
                    Text = item.IconGlyph ?? "",
                    FontSize = 13,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                glyph.Style = (Style)FindResource("Text.IconGlyph");
                iconEl = glyph;
            }
            Grid.SetColumn(iconEl, 0);

            var label = new TextBlock
            {
                Text = item.Label,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            Grid.SetColumn(label, 1);

            grid.Children.Add(iconEl);
            grid.Children.Add(label);

            var btn = new Button
            {
                Style = (Style)FindResource("Button.MenuRow"),
                IsEnabled = item.IsEnabled,
                Content = grid
            };
            AutomationProperties.SetName(btn, item.Label);
            btn.Click += (_, e) =>
            {
                e.Handled = true;
                if (!item.IsEnabled) return;
                CloseContextMenu(animate: true, afterClose: item.Execute);
            };
            ContextMenuItemsPanel.Children.Add(btn);
        }

        // Measure to clamp & flip beside pointer within visible window bounds.
        // InvalidateMeasure forces recalculation when switching from a shorter menu to a taller one.
        ContextMenuItemsPanel.InvalidateMeasure();
        ContextMenuCard.InvalidateMeasure();
        ContextMenuCard.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = Math.Max(ContextMenuCard.MinWidth, ContextMenuCard.DesiredSize.Width);
        double h = ContextMenuCard.DesiredSize.Height;

        double left = pointerInRoot.X + 2;
        double top = pointerInRoot.Y + 2;
        if (left + w + 12 > RootLayout.ActualWidth) left = pointerInRoot.X - w - 2;
        if (top + h + 12 > RootLayout.ActualHeight) top = pointerInRoot.Y - h - 2;
        left = Math.Max(12, Math.Min(left, Math.Max(12, RootLayout.ActualWidth - w - 12)));
        top = Math.Max(12, Math.Min(top, Math.Max(12, RootLayout.ActualHeight - h - 12)));

        Canvas.SetLeft(ContextMenuCard, left);
        Canvas.SetTop(ContextMenuCard, top);

        AnimateConfirmPopupOpen(ContextMenuOverlay, ContextMenuCard, ContextMenuCardScale);
    }

    public void CloseContextMenu(bool animate = true, Action? afterClose = null)
    {
        if (_isClosingContextMenu || ContextMenuOverlay.Visibility != Visibility.Visible)
        {
            afterClose?.Invoke();
            return;
        }
        _activeContextMenuKind = ContextMenuKind.None;

        if (!animate)
        {
            AnimateConfirmPopupClose(ContextMenuOverlay, ContextMenuCard, ContextMenuCardScale, animate: false,
                () => { }, () => { });
            afterClose?.Invoke();
            return;
        }

        _isClosingContextMenu = true;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(ContextMenuCard.Opacity, 0.0, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            _isClosingContextMenu = false;
            ContextMenuOverlay.Visibility = Visibility.Collapsed;
            ContextMenuCard.BeginAnimation(OpacityProperty, null);
            ContextMenuCard.Opacity = 1.0;
            ContextMenuCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ContextMenuCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            ContextMenuCardScale.ScaleX = 1.0;
            ContextMenuCardScale.ScaleY = 1.0;
            afterClose?.Invoke();
        };
        ContextMenuCard.BeginAnimation(OpacityProperty, fade);
        ContextMenuCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
        ContextMenuCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
    }

    private void OnContextMenuBackdropClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseContextMenu(animate: true);
    }

    // -------------------------------------------------------------------
    // "Set a Custom Value" Modal (Adjust / Filters / Crop Transform)
    // -------------------------------------------------------------------
    private void OpenCustomValueForTool(ContextMenuKind kind, string toolName)
    {
        if (kind == ContextMenuKind.CropPresetTool)
        {
            OpenCustomCropModalPrefilled(toolName);
            return;
        }

        _customValueKind = kind;
        _customValueToolName = toolName;
        if (kind == ContextMenuKind.AdjustTool)
        {
            _customValueMin = AdjustmentFilters.Minimum(toolName);
            _customValueMax = 100;
            _customValueDefault = 0;
        }
        else if (kind == ContextMenuKind.FilterTool)
        {
            _customValueMin = 0;
            _customValueMax = 100;
            _customValueDefault = 100;
        }
        else if (kind == ContextMenuKind.CropTransformTool)
        {
            var def = CropTransformDefs.FirstOrDefault(d => d.Name == toolName);
            _customValueMin = def.Min;
            _customValueMax = def.Max;
            _customValueDefault = 0;
        }
        else return;

        _isClosingCustomValueModal = false;
        CustomValueTitleText.Text = toolName.ToUpperInvariant();
        string displayName = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(toolName.ToLowerInvariant());
        CustomValueLabelText.Text = $"{displayName} Value:";
        CustomValueTextBox.Text = _customValueDefault.ToString("0", CultureInfo.InvariantCulture);
        ValidateCustomValueInput();

        CustomValueModalOverlay.BeginAnimation(OpacityProperty, null);
        CustomValueModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        CustomValueModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        CustomValueModalOverlay.Opacity = 0.0;
        CustomValueModalCardScale.ScaleX = 0.94;
        CustomValueModalCardScale.ScaleY = 0.94;
        CustomValueModalOverlay.Visibility = Visibility.Visible;
        CustomValueTextBox.Focus();
        CustomValueTextBox.SelectAll();

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        CustomValueModalOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        CustomValueModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        CustomValueModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
    }

    private void OpenCustomCropModalPrefilled(string presetName)
    {
        OpenCustomCropModal();
        var def = CropDefs.FirstOrDefault(d => string.Equals(d.Name, presetName, StringComparison.Ordinal));
        if (def.Ratio is { } ratio)
        {
            CustomCropUnitsCombo.SelectedIndex = 0; // Ratio
            if (presetName.Contains(':'))
            {
                var parts = presetName.Split(':');
                CustomCropWidthTextBox.Text = parts[0];
                CustomCropHeightTextBox.Text = parts[1];
            }
            else if (Math.Abs(ratio - 1.0) < 0.001)
            {
                CustomCropWidthTextBox.Text = "1";
                CustomCropHeightTextBox.Text = "1";
            }
            else
            {
                CustomCropWidthTextBox.Text = ratio.ToString("0.##", CultureInfo.InvariantCulture);
                CustomCropHeightTextBox.Text = "1";
            }
            ValidateCustomCropInputs();
        }
    }

    public void CloseCustomValueModal(bool animate = true)
    {
        if (_isClosingCustomValueModal || CustomValueModalOverlay.Visibility != Visibility.Visible) return;
        if (!animate)
        {
            CustomValueModalOverlay.BeginAnimation(OpacityProperty, null);
            CustomValueModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            CustomValueModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            CustomValueModalOverlay.Visibility = Visibility.Collapsed;
            CustomValueModalOverlay.Opacity = 1.0;
            CustomValueModalCardScale.ScaleX = 1.0;
            CustomValueModalCardScale.ScaleY = 1.0;
            return;
        }

        _isClosingCustomValueModal = true;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(CustomValueModalOverlay.Opacity, 0.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            _isClosingCustomValueModal = false;
            CustomValueModalOverlay.Visibility = Visibility.Collapsed;
            CustomValueModalOverlay.BeginAnimation(OpacityProperty, null);
            CustomValueModalOverlay.Opacity = 1.0;
            CustomValueModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            CustomValueModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            CustomValueModalCardScale.ScaleX = 1.0;
            CustomValueModalCardScale.ScaleY = 1.0;
        };
        CustomValueModalOverlay.BeginAnimation(OpacityProperty, fade);
        CustomValueModalCardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
        CustomValueModalCardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
    }

    private bool ValidateCustomValueInput()
    {
        if (CustomValueSaveButton == null || CustomValueErrorText == null) return false;
        string raw = CustomValueTextBox.Text.Trim();
        bool valid = double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out double val)
            || double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out val);
        if (!valid || !double.IsFinite(val) || val < _customValueMin || val > _customValueMax)
        {
            CustomValueErrorText.Text = $"Enter a number between {_customValueMin:0} and {_customValueMax:0}.";
            CustomValueErrorText.Visibility = Visibility.Visible;
            CustomValueSaveButton.IsEnabled = false;
            return false;
        }
        CustomValueErrorText.Visibility = Visibility.Collapsed;
        CustomValueSaveButton.IsEnabled = true;
        return true;
    }

    private void OnCustomValueTextChanged(object sender, TextChangedEventArgs e) => ValidateCustomValueInput();

    private void OnCustomValueTextBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ValidateCustomValueInput())
        {
            OnCustomValueSaveClick(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CloseCustomValueModal(animate: true);
            e.Handled = true;
        }
    }

    private void OnCustomValueBackdropClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseCustomValueModal(animate: true);
    }

    private void OnCustomValueCancelClick(object sender, RoutedEventArgs e) => CloseCustomValueModal(animate: true);

    private void OnCustomValueSaveClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateCustomValueInput()) return;
        string raw = CustomValueTextBox.Text.Trim();
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out double val) &&
            !double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out val))
            return;
        double clamped = Math.Clamp(Math.Round(val), _customValueMin, _customValueMax);

        if (_customValueKind == ContextMenuKind.AdjustTool)
        {
            if (Math.Abs(AdjustValues.GetValueOrDefault(_customValueToolName) - clamped) > 0.001)
            {
                RecordCurrentStateForUndo();
                AdjustValues[_customValueToolName] = clamped;
                SyncAdjustRuler();
                RefreshAdjustedPreview();
            }
        }
        else if (_customValueKind == ContextMenuKind.FilterTool)
        {
            if (Math.Abs(FilterIntensities.GetValueOrDefault(_customValueToolName, 100) - clamped) > 0.001)
            {
                RecordCurrentStateForUndo();
                FilterIntensities[_customValueToolName] = clamped;
                SyncFilterControls();
                RefreshAdjustedPreview();
            }
        }
        else if (_customValueKind == ContextMenuKind.CropTransformTool && _playbackItem is { } cropClip)
        {
            var updated = _customValueToolName switch
            {
                "STRAIGHTEN" => cropClip.Crop with { Straighten = clamped },
                "VERTICAL" => cropClip.Crop with { Vertical = clamped },
                "HORIZONTAL" => cropClip.Crop with { Horizontal = clamped },
                _ => cropClip.Crop
            };
            CommitCrop(updated, syncControls: true);
            CropTransformValueChanged?.Invoke(_customValueToolName, clamped);
        }

        CloseCustomValueModal(animate: true);
    }

    // -------------------------------------------------------------------
    // Icon & visual-tree helpers
    // -------------------------------------------------------------------
    private UIElement CreateChevronIcon(bool left) => new Control
    {
        Style = (Style)FindResource(left ? "Icon.ChevronLeft" : "Icon.ChevronRight"),
        Width = 12,
        Height = 12,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center
    };

    private UIElement CreateSpeedometerMenuIcon() => new Control
    {
        Style = (Style)FindResource("Icon.Speedometer"),
        Width = 14,
        Height = 14,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center
    };

    private UIElement CreateTrimEdgeIcon(bool left)
    {
        var canvas = new Canvas { Width = 14, Height = 14 };
        // Vertical bar + bracket/arrow indicating trimming the left or right edge to the playhead
        string data = left
            ? "M 2,2 L 2,12 M 12,4 L 6,7 L 12,10"
            : "M 12,2 L 12,12 M 2,4 L 8,7 L 2,10";
        var p = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(data),
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        };
        p.SetResourceReference(Shape.StrokeProperty, "Brush.TextPrimary");
        canvas.Children.Add(p);
        return new Viewbox { Width = 14, Height = 14, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = canvas };
    }

    private UIElement CreateClipClipGoChevronsIcon()
    {
        var canvas = new Canvas { Width = 18, Height = 14 };
        foreach (double dx in new[] { 1.5, 6.5, 11.5 })
        {
            var p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse($"M {dx},2 L {dx + 4.5},7 L {dx},12"),
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            p.SetResourceReference(Shape.StrokeProperty, "Brush.TextPrimary");
            canvas.Children.Add(p);
        }
        return new Viewbox { Width = 14, Height = 14, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = canvas };
    }

    private UIElement CreateSaveFrameIcon()
    {
        var host = new Grid { Width = 15, Height = 15, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var frameGlyph = new TextBlock { Text = "\uEB9F", FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        frameGlyph.Style = (Style)FindResource("Text.IconGlyph");
        var plusBg = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -1, -1) };
        plusBg.SetResourceReference(Border.BackgroundProperty, "Brush.FloatingPanel");
        var plusGlyph = new TextBlock { Text = "\uE710", FontSize = 6.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        plusGlyph.Style = (Style)FindResource("Text.IconGlyph");
        plusBg.Child = plusGlyph;
        host.Children.Add(frameGlyph);
        host.Children.Add(plusBg);
        return host;
    }

    private static DependencyObject? GetUiParent(DependencyObject? node)
    {
        if (node == null) return null;
        if (node is Visual || node is System.Windows.Media.Media3D.Visual3D)
            return VisualTreeHelper.GetParent(node);
        return LogicalTreeHelper.GetParent(node);
    }

    private HistoryEntryVisual? FindHistoryEntryVisual(DependencyObject? source)
    {
        for (var cur = source; cur != null; cur = GetUiParent(cur))
        {
            if (cur is Grid g && g.Tag is HistoryEntryVisual v && IsDescendantOf(g, HistoryEntriesPanel))
                return v;
        }
        return null;
    }

    private static T? FindAncestor<T>(DependencyObject? source) where T : DependencyObject
    {
        for (var cur = source; cur != null; cur = GetUiParent(cur))
            if (cur is T match) return match;
        return null;
    }

    private static FrameworkElement? FindAncestorByName(DependencyObject? source, string name)
    {
        for (var cur = source; cur != null; cur = GetUiParent(cur))
            if (cur is FrameworkElement fe && fe.Name == name) return fe;
        return null;
    }

    private static FrameworkElement? FindAncestorByNameSuffix(DependencyObject? source, string suffix)
    {
        for (var cur = source; cur != null; cur = GetUiParent(cur))
            if (cur is FrameworkElement fe && fe.Name.EndsWith(suffix, StringComparison.Ordinal)) return fe;
        return null;
    }

    private static bool IsInsideElement(DependencyObject? node, FrameworkElement target)
    {
        for (var cur = node; cur != null; cur = GetUiParent(cur))
            if (ReferenceEquals(cur, target)) return true;
        return false;
    }
}
