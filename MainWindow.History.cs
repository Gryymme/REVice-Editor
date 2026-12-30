using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using REViceEditor.Controls;
using REViceEditor.Export;

namespace REViceEditor;

public partial class MainWindow
{
    private const int HistoryLimit = 100;
    private const double HistoryPillGap = 10.0;
    private const double HistoryPillSlotWidth = 75.0; // 2*34 + 1 divider + 2 margin + 4 padding

    private sealed record ClipState(TimelineClip Clip, double TrimStart, double TrimEnd, REViceEditor.Export.CropState Crop, double Speed);

    private sealed record EditorSnapshot(
        ClipState[] Clips,
        PhotoDocument? Photo,
        CropState PhotoCrop,
        int SelectedIndex,
        double AudioVolume,
        bool IsAudioMuted,
        double SavedVolumeBeforeMute,
        int AudioChannelIndex,
        string SelectedAdjust,
        Dictionary<string, double> AdjustValues,
        string SelectedFilter,
        Dictionary<string, double> FilterIntensities);

    private readonly Stack<EditorSnapshot> _undoStack = new();
    private readonly Stack<EditorSnapshot> _redoStack = new();
    private bool _restoringHistory;
    private bool _historyPillVisible;
    private EditorSnapshot? _trimDragPendingSnapshot;
    private EditorSnapshot? _volumeDragPendingSnapshot;
    private EditorSnapshot? _cleanSnapshot;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public bool IsHistoryPillShown => _historyPillVisible;
    public bool HasUnsavedEdits => (_clips.Count > 0 || _photo != null) && _cleanSnapshot != null &&
        !SnapshotsEqual(CaptureSnapshot(), _cleanSnapshot);

    private EditorSnapshot CaptureSnapshot()
    {
        var clips = _clips.Select(c => new ClipState(c, c.TrimStart, c.TrimEnd, c.Crop, c.Speed)).ToArray();
        int selectedIndex = _selectedClip == null ? -1 : _clips.IndexOf(_selectedClip);
        return new EditorSnapshot(
            clips,
            _photo,
            _photoCrop,
            selectedIndex,
            Math.Clamp(AudioVolume, 0.0, 100.0),
            _isMuted,
            _savedVolumeBeforeMute,
            _selectedAudioChannelIndex,
            SelectedAdjust,
            new Dictionary<string, double>(AdjustValues),
            SelectedFilter,
            new Dictionary<string, double>(FilterIntensities, StringComparer.Ordinal));
    }

    private static bool SnapshotsEqual(EditorSnapshot a, EditorSnapshot b)
    {
        if (a.Clips.Length != b.Clips.Length || a.Photo != b.Photo || a.PhotoCrop != b.PhotoCrop ||
            a.SelectedIndex != b.SelectedIndex && a.Clips.Length == 0 ||
            Math.Abs(a.AudioVolume - b.AudioVolume) > 0.001 ||
            a.IsAudioMuted != b.IsAudioMuted ||
            a.AudioChannelIndex != b.AudioChannelIndex ||
            a.SelectedFilter != b.SelectedFilter ||
            !ValuesEqual(a.AdjustValues, b.AdjustValues) ||
            a.FilterIntensities.Count != b.FilterIntensities.Count)
            return false;

        for (int i = 0; i < a.Clips.Length; i++)
        {
            if (!ReferenceEquals(a.Clips[i].Clip, b.Clips[i].Clip) ||
                Math.Abs(a.Clips[i].TrimStart - b.Clips[i].TrimStart) > 0.0001 ||
                Math.Abs(a.Clips[i].TrimEnd - b.Clips[i].TrimEnd) > 0.0001 ||
                a.Clips[i].Crop != b.Clips[i].Crop || a.Clips[i].Speed != b.Clips[i].Speed)
                return false;
        }

        foreach (var (k, v) in a.FilterIntensities)
            if (!b.FilterIntensities.TryGetValue(k, out var bv) || Math.Abs(v - bv) > 0.001)
                return false;

        return true;
    }

    private static bool ValuesEqual(Dictionary<string, double> a, Dictionary<string, double> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out double value) && Math.Abs(value - pair.Value) <= .001);

    private void PushUndoSnapshot(EditorSnapshot before)
    {
        if (_restoringHistory) return;
        _undoStack.Push(before);
        if (_undoStack.Count > HistoryLimit)
        {
            var kept = _undoStack.Take(HistoryLimit).Reverse().ToArray();
            _undoStack.Clear();
            foreach (var s in kept) _undoStack.Push(s);
        }
        _redoStack.Clear();
        DisposeUnreferencedClips();
        UpdateHistoryButtons();
    }

    private void RecordCurrentStateForUndo()
    {
        if (_restoringHistory) return;
        PushUndoSnapshot(CaptureSnapshot());
    }

    private void ResetHistory()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _trimDragPendingSnapshot = null;
        _volumeDragPendingSnapshot = null;
        _cleanSnapshot = _clips.Count > 0 || _photo != null ? CaptureSnapshot() : null;
        DisposeUnreferencedClips();
        UpdateHistoryButtons();
    }

    private void DisposeUnreferencedClips()
    {
        var live = new HashSet<TimelineClip>(_clips);
        if (_candidate != null) live.Add(_candidate);
        if (_playbackItem != null) live.Add(_playbackItem);
        foreach (var s in _undoStack)
            foreach (var c in s.Clips) live.Add(c.Clip);
        foreach (var s in _redoStack)
            foreach (var c in s.Clips) live.Add(c.Clip);

        foreach (var clip in _speedPreviewCache.Where(clip => !live.Contains(clip)).ToArray())
            DisposeSpeedPreview(clip);

        var toDispose = _thumbnailCache.Concat(_previewOwners).Distinct().Where(c => !live.Contains(c)).ToArray();
        foreach (var clip in toDispose)
            DisposeTimelineClip(clip);
    }

    private void UpdateHistoryButtons()
    {
        if (UndoButton != null) UndoButton.IsEnabled = _undoStack.Count > 0;
        if (RedoButton != null) RedoButton.IsEnabled = _redoStack.Count > 0;
        if (MenuUndoButton != null) MenuUndoButton.IsEnabled = _undoStack.Count > 0;
        if (MenuRedoButton != null) MenuRedoButton.IsEnabled = _redoStack.Count > 0;
    }

    private void OnUndoClick(object sender, RoutedEventArgs e) => Undo();
    private void OnRedoClick(object sender, RoutedEventArgs e) => Redo();

    public bool Undo()
    {
        if (_undoStack.Count == 0) return false;
        var current = CaptureSnapshot();
        var target = _undoStack.Pop();
        _redoStack.Push(current);
        ApplySnapshot(target, current);
        UpdateHistoryButtons();
        return true;
    }

    public bool Redo()
    {
        if (_redoStack.Count == 0) return false;
        var current = CaptureSnapshot();
        var target = _redoStack.Pop();
        _undoStack.Push(current);
        ApplySnapshot(target, current);
        UpdateHistoryButtons();
        return true;
    }

    private void ApplySnapshot(EditorSnapshot snapshot, EditorSnapshot current)
    {
        _restoringHistory = true;
        try
        {
            CancelCandidate();
            CancelStripScrub();
            CancelAudioChannelPreview();
            CancelCropGestures();
            CloseAdjustSpeedModal(animate: false);
            CancelAudioVolumeEdit();
            if (snapshot.Photo != null || current.Photo != null)
            {
                AdjustRulerSlider.CancelDrag();
                FilterIntensitySlider.CancelDrag();
                CloseCustomCropModal(animate: false);
                RestorePictureEdits(snapshot);
                if (snapshot.Photo is not { } photo)
                {
                    ClearPhotoDocument();
                    ApplyStaticPreviewState(isEmpty: true);
                }
                else
                {
                    if (_photo != photo) PresentPhoto(photo, snapshot.PhotoCrop);
                    _photoCrop = snapshot.PhotoCrop;
                    SyncCropControls();
                    RefreshAdjustedPreview();
                }
                SetPreviewStatus("");
                return;
            }
            if (OnlyFiltersChanged(snapshot, current))
            {
                AdjustRulerSlider.CancelDrag();
                FilterIntensitySlider.CancelDrag();
                RestoreFilters(snapshot);
                if (_isPlaying) SetPreviewPlaying(false, capturePosition: true);
                else RefreshAdjustedPreview();
                return;
            }

            bool speedChanged = snapshot.Clips.Any(state => state.Clip.Speed != state.Speed);
            SetPreviewPlaying(false, capturePosition: speedChanged && _isPlaying);
            var anchorClip = speedChanged && _clips.Count > 0 ? ClipAt(_editedPlayhead) : null;
            double anchorTime = anchorClip?.SourceTime(_editedPlayhead) ?? 0;
            _trimDragHandle?.CancelDrag();
            _playheadThumb?.CancelDrag();
            AdjustRulerSlider.CancelDrag();
            FilterIntensitySlider.CancelDrag();

            bool hadPlaybackItem = _playbackItem != null && snapshot.Clips.Any(c => ReferenceEquals(c.Clip, _playbackItem));
            if (!hadPlaybackItem) ReleaseCurrentPlayer();

            bool hadClips = _clips.Count > 0;
            var prevVisuals = hadClips ? CaptureClipVisuals() : [];
            bool sameOrder = hadClips && _clips.Count == snapshot.Clips.Length &&
                _clips.Zip(snapshot.Clips).All(pair => ReferenceEquals(pair.First, pair.Second.Clip));

            _clips.Clear();
            foreach (var state in snapshot.Clips)
            {
                state.Clip.TrimStart = state.TrimStart;
                state.Clip.TrimEnd = state.TrimEnd;
                state.Clip.Crop = state.Crop;
                state.Clip.Speed = state.Speed;
                _clips.Add(state.Clip);
            }

            _selectedClip = _clips.Count == 0
                ? null
                : _clips[Math.Clamp(snapshot.SelectedIndex >= 0 ? snapshot.SelectedIndex : 0, 0, _clips.Count - 1)];

            // Restore audio state without animation or redundant preview regeneration.
            _savedVolumeBeforeMute = snapshot.SavedVolumeBeforeMute > 0 ? snapshot.SavedVolumeBeforeMute : 100.0;
            _isMuted = snapshot.IsAudioMuted;
            AudioMuteButton.IsChecked = _isMuted;
            UpdateMuteAccessibilityAndIcon(_isMuted, animate: false);

            _isAnimatingMute = true;
            AudioVolumeSlider.BeginAnimation(RangeBase.ValueProperty, null);
            AudioVolumeSlider.Value = snapshot.AudioVolume;
            AudioVolumeText.Text = $"{Math.Round(snapshot.AudioVolume):0}%";
            _isAnimatingMute = false;

            _selectedAudioChannelIndex = Math.Clamp(snapshot.AudioChannelIndex, 0, 2);
            switch (_selectedAudioChannelIndex)
            {
                case 1: AudioStereoTab.IsChecked = true; break;
                case 2: AudioMonoTab.IsChecked = true; break;
                default: AudioDefaultTab.IsChecked = true; break;
            }
            UpdateAudioChannelIndicator(animate: false);

            RestorePictureEdits(snapshot);
            SyncCropControls();

            if (_clips.Count == 0)
            {
                RebuildTimeline();
                _editedPlayhead = 0;
                SetTrimRange(0, 1);
                SetTimelineZoom(MinZoom);
                ApplyStaticPreviewState(isEmpty: true);
                SetPreviewStatus("");
            }
            else if (sameOrder)
            {
                RecalculateClipStarts();
                if (anchorClip != null) _editedPlayhead = anchorClip.EditedTime(anchorTime);
                ApplyStaticPreviewState(isEmpty: false);
                _editedPlayhead = Math.Clamp(_editedPlayhead, 0, TimelineDuration);
                UpdateTimelineScale();
                UpdateFilmstripClip();
                UpdateClipSelection();
                SeekPreview(_editedPlayhead);
                AnimateTimelineTransition(prevVisuals);
                UpdatePreviewAudioVolume();
                ApplyPreviewAudioChannelMode();
                SetPreviewStatus("");
            }
            else
            {
                RebuildTimeline();
                ApplyStaticPreviewState(isEmpty: false);
                _editedPlayhead = Math.Clamp(_editedPlayhead, 0, TimelineDuration);
                UpdateTimelineScale();
                UpdateFilmstripClip();
                UpdateTrimVisuals();
                SeekPreview(_editedPlayhead);
                UpdatePreviewAudioVolume();
                ApplyPreviewAudioChannelMode();
                SetPreviewStatus("");
            }
        }
        finally
        {
            _suppressSliderCallback = false;
            _restoringHistory = false;
        }
    }

    private void RestorePictureEdits(EditorSnapshot snapshot)
    {
        _suppressSliderCallback = true;
        AdjustValues = new(snapshot.AdjustValues);
        SelectedAdjust = snapshot.SelectedAdjust;
        foreach (var child in AdjustButtonsRow.Children.OfType<RadioButton>())
            child.IsChecked = string.Equals(child.Tag as string, SelectedAdjust, StringComparison.Ordinal);
        if (string.IsNullOrEmpty(SelectedAdjust))
        {
            SelectedAdjustLabel.BeginAnimation(OpacityProperty, null);
            AdjustRulerSlider.BeginAnimation(OpacityProperty, null);
            SelectedAdjustLabel.Opacity = 0;
            AdjustRulerSlider.Opacity = 0;
            AdjustRulerSlider.IsHitTestVisible = false;
        }
        else
        {
            SelectedAdjustLabel.Text = SelectedAdjust;
            SyncAdjustRuler();
            SelectedAdjustLabel.Opacity = 1;
            AdjustRulerSlider.Opacity = 1;
            AdjustRulerSlider.IsHitTestVisible = true;
        }
        RestoreFilters(snapshot);
        _suppressSliderCallback = false;
    }

    private static bool OnlyFiltersChanged(EditorSnapshot target, EditorSnapshot current) =>
        target.SelectedIndex == current.SelectedIndex &&
        target.SelectedAdjust == current.SelectedAdjust &&
        target.SavedVolumeBeforeMute == current.SavedVolumeBeforeMute &&
        target.Clips.SequenceEqual(current.Clips) &&
        (target.SelectedFilter != current.SelectedFilter || !ValuesEqual(target.FilterIntensities, current.FilterIntensities)) &&
        SnapshotsEqual(target, current with { SelectedFilter = target.SelectedFilter, FilterIntensities = target.FilterIntensities });

    private void RestoreFilters(EditorSnapshot snapshot)
    {
        FilterIntensities.Clear();
        foreach (var (name, intensity) in snapshot.FilterIntensities) FilterIntensities[name] = intensity;
        SelectedFilter = snapshot.SelectedFilter;
        SyncFilterControls();
    }

    private void OnCancelProjectClick(object sender, RoutedEventArgs e)
    {
        if (_clips.Count > 0 || IsImageMode) OpenCancelConfirmPopup();
    }

    private bool _isClosingCancelConfirm;
    private bool _isClosingOpenConfirm;
    private string? _droppedReplacementPath;

    public void OpenCancelConfirmPopup()
    {
        CloseOpenConfirmPopup(animate: false);
        _isClosingCancelConfirm = false;
        PositionCancelConfirmPopup();
        AnimateConfirmPopupOpen(CancelConfirmOverlay, CancelConfirmCard, CancelConfirmCardScale);
        DiscardChangesButton.Focus();
    }

    public void CloseCancelConfirmPopup(bool animate = true)
    {
        if (_isClosingCancelConfirm || CancelConfirmOverlay.Visibility != Visibility.Visible) return;
        AnimateConfirmPopupClose(CancelConfirmOverlay, CancelConfirmCard, CancelConfirmCardScale, animate,
            () => _isClosingCancelConfirm = true, () => _isClosingCancelConfirm = false);
    }

    private void PositionCancelConfirmPopup()
    {
        if (CancelButton == null || RootLayout == null || CancelConfirmCard == null) return;
        Point pt = CancelButton.TranslatePoint(new Point(CancelButton.ActualWidth, CancelButton.ActualHeight + 6), RootLayout);
        double cardWidth = CancelConfirmCard.Width > 0 ? CancelConfirmCard.Width : 184;
        double left = Math.Max(12, Math.Min(pt.X - cardWidth, RootLayout.ActualWidth - cardWidth - 12));
        Canvas.SetLeft(CancelConfirmCard, left);
        Canvas.SetTop(CancelConfirmCard, pt.Y);
    }

    private void OnCancelConfirmBackdropClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseCancelConfirmPopup(animate: true);
    }

    private void OnDiscardChangesClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_isClosingCancelConfirm || !CancelConfirmOverlay.IsVisible) return;
        CloseCancelConfirmPopup(animate: false);
        ClearTimeline();
    }

    public void OpenOpenConfirmPopup() => ShowOpenConfirmPopup(null);

    private void ShowOpenConfirmPopup(string? droppedPath)
    {
        CloseCancelConfirmPopup(animate: false);
        _droppedReplacementPath = droppedPath;
        string label = droppedPath == null ? "Choose Another File" : "Open Dropped File";
        ChooseAnotherVideoButton.Content = label;
        System.Windows.Automation.AutomationProperties.SetName(ChooseAnotherVideoButton, label);
        _isClosingOpenConfirm = false;
        PositionOpenConfirmPopup();
        AnimateConfirmPopupOpen(OpenConfirmOverlay, OpenConfirmCard, OpenConfirmCardScale);
        ChooseAnotherVideoButton.Focus();
    }

    public void CloseOpenConfirmPopup(bool animate = true)
    {
        _droppedReplacementPath = null;
        if (_isClosingOpenConfirm || OpenConfirmOverlay.Visibility != Visibility.Visible) return;
        AnimateConfirmPopupClose(OpenConfirmOverlay, OpenConfirmCard, OpenConfirmCardScale, animate,
            () => _isClosingOpenConfirm = true, () => _isClosingOpenConfirm = false);
    }

    private void PositionOpenConfirmPopup()
    {
        if (OpenVideoButton == null || RootLayout == null || OpenConfirmCard == null) return;
        Point pt = OpenVideoButton.TranslatePoint(new Point(0, OpenVideoButton.ActualHeight + 6), RootLayout);
        double cardWidth = OpenConfirmCard.Width > 0 ? OpenConfirmCard.Width : 184;
        double left = Math.Max(12, Math.Min(pt.X, RootLayout.ActualWidth - cardWidth - 12));
        Canvas.SetLeft(OpenConfirmCard, left);
        Canvas.SetTop(OpenConfirmCard, pt.Y);
    }

    private void OnOpenConfirmBackdropClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseOpenConfirmPopup(animate: true);
    }

    private void OnChooseAnotherVideoClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_isClosingOpenConfirm) return;
        string? droppedPath = _droppedReplacementPath;
        CloseOpenConfirmPopup(animate: false);
        if (droppedPath != null) RequestOpen(droppedPath, append: false);
        else ChooseVideo(false);
    }

    private static void AnimateConfirmPopupOpen(Grid overlay, Border card, ScaleTransform scale)
    {
        overlay.Visibility = Visibility.Visible;
        card.BeginAnimation(OpacityProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        card.Opacity = 0.0;
        scale.ScaleX = 0.94;
        scale.ScaleY = 0.94;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        card.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
    }

    private static void AnimateConfirmPopupClose(Grid overlay, Border card, ScaleTransform scale, bool animate,
        Action markClosing, Action markClosed)
    {
        if (!animate)
        {
            card.BeginAnimation(OpacityProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            overlay.Visibility = Visibility.Collapsed;
            card.Opacity = 1.0;
            scale.ScaleX = 1.0;
            scale.ScaleY = 1.0;
            return;
        }

        markClosing();
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(card.Opacity, 0.0, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            markClosed();
            overlay.Visibility = Visibility.Collapsed;
            card.BeginAnimation(OpacityProperty, null);
            card.Opacity = 1.0;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            scale.ScaleX = 1.0;
            scale.ScaleY = 1.0;
        };
        card.BeginAnimation(OpacityProperty, fade);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
    }

    public void ClearTimeline()
    {
        bool canceledInitialLoad = IsInitialVideoLoading;
        CancelCandidate();
        if (IsImageMode && _clips.Count == 0)
        {
            CancelCropGestures();
            if (_photo != null) PushUndoSnapshot(CaptureSnapshot());
            ClearPhotoDocument();
            ResetProjectAdjustments();
            ResetProjectFilters();
            ApplyStaticPreviewState(isEmpty: true);
            RefreshAdjustedPreview();
            SetPreviewStatus("");
            return;
        }
        if (_clips.Count == 0)
        {
            if (canceledInitialLoad) SetPreviewStatus("");
            return;
        }
        CancelStripScrub();
        CancelAudioChannelPreview();
        SetPreviewPlaying(false);
        PushUndoSnapshot(CaptureSnapshot());
        ReleaseCurrentPlayer();
        ResetProjectAdjustments();
        ResetProjectFilters();
        _clips.Clear();
        _selectedClip = null;
        _cleanSnapshot = null;
        _editedPlayhead = 0;
        _userEditedSaveFileName = false;
        RebuildTimeline();
        SetTrimRange(0, 1);
        SetTimelineZoom(MinZoom);
        ApplyStaticPreviewState(isEmpty: true);
        SetPreviewStatus("");
    }

    private int _toolbarAnimVersion;

    private void OnOpenVideoButtonSizeChanged(object sender, SizeChangedEventArgs e) => UpdateHistoryPillLayout(animate: false);

    private void UpdateHistoryPillLayout(bool animate)
    {
        if (HistoryPill == null || PreviewZoomPill == null || ThemeToggleButton == null || OpenVideoButton == null) return;
        double openWidth = OpenVideoButton.ActualWidth > 0 ? OpenVideoButton.ActualWidth : OpenVideoButton.DesiredSize.Width;
        if (openWidth <= 0) openWidth = 104.0;

        double historyX = openWidth + HistoryPillGap;
        double historyWidth = HistoryPill.ActualWidth > 0 ? HistoryPill.ActualWidth : HistoryPillSlotWidth;
        double zoomX = historyX + historyWidth + HistoryPillGap;
        double zoomWidth = PreviewZoomPill.ActualWidth > 0 ? PreviewZoomPill.ActualWidth : HistoryPillSlotWidth;
        double gearHiddenX = historyX;
        double gearShownX = zoomX + zoomWidth + HistoryPillGap;

        HistoryPillTransform.X = historyX;
        PreviewZoomPillTransform.X = zoomX;
        double targetGearX = _historyPillVisible ? gearShownX : gearHiddenX;
        UpdateStatusTextBounds();

        int version = ++_toolbarAnimVersion;

        void StopToolbarAnimations()
        {
            double curGearX = ThemeGearTransform.X;
            double curHistOp = HistoryPill.Opacity;
            double curHistRad = HistoryPillBlur.Radius;
            double curZoomOp = PreviewZoomPill.Opacity;
            double curZoomRad = PreviewZoomPillBlur.Radius;
            ThemeGearTransform.BeginAnimation(TranslateTransform.XProperty, null);
            ThemeGearTransform.X = curGearX;
            HistoryPill.BeginAnimation(OpacityProperty, null);
            HistoryPill.Opacity = curHistOp;
            HistoryPillBlur.BeginAnimation(BlurEffect.RadiusProperty, null);
            HistoryPillBlur.Radius = curHistRad;
            PreviewZoomPill.BeginAnimation(OpacityProperty, null);
            PreviewZoomPill.Opacity = curZoomOp;
            PreviewZoomPillBlur.BeginAnimation(BlurEffect.RadiusProperty, null);
            PreviewZoomPillBlur.Radius = curZoomRad;
        }

        void SetPillsInteractive(bool enabled)
        {
            HistoryPill.IsHitTestVisible = enabled;
            HistoryPill.IsEnabled = enabled;
            PreviewZoomPill.IsHitTestVisible = enabled;
            PreviewZoomPill.IsEnabled = enabled;
            if (enabled) UpdatePreviewZoomButtons();
        }

        if (!animate)
        {
            StopToolbarAnimations();
            ThemeGearTransform.X = targetGearX;
            double op = _historyPillVisible ? 1.0 : 0.0;
            double rad = _historyPillVisible ? 0.0 : 8.0;
            Visibility vis = _historyPillVisible ? Visibility.Visible : Visibility.Collapsed;
            HistoryPill.Opacity = op;
            HistoryPillBlur.Radius = rad;
            HistoryPill.Visibility = vis;
            PreviewZoomPill.Opacity = op;
            PreviewZoomPillBlur.Radius = rad;
            PreviewZoomPill.Visibility = vis;
            SetPillsInteractive(_historyPillVisible);
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var dur = TimeSpan.FromMilliseconds(220);
        StopToolbarAnimations();

        if (_historyPillVisible)
        {
            // Stage 1: slide three-dot menu right to make room for both pills.
            SetPillsInteractive(false);
            var slide = new DoubleAnimation(targetGearX, dur) { EasingFunction = ease };
            slide.Completed += (_, _) =>
            {
                if (version != _toolbarAnimVersion || !_historyPillVisible) return;
                // Stage 2: once arrived, fade/unblur both pills in together.
                HistoryPill.Visibility = Visibility.Visible;
                PreviewZoomPill.Visibility = Visibility.Visible;
                SetPillsInteractive(true);
                HistoryPill.BeginAnimation(OpacityProperty, new DoubleAnimation(HistoryPill.Opacity, 1.0, dur) { EasingFunction = ease });
                HistoryPillBlur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(HistoryPillBlur.Radius, 0.0, dur) { EasingFunction = ease });
                PreviewZoomPill.BeginAnimation(OpacityProperty, new DoubleAnimation(PreviewZoomPill.Opacity, 1.0, dur) { EasingFunction = ease });
                PreviewZoomPillBlur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(PreviewZoomPillBlur.Radius, 0.0, dur) { EasingFunction = ease });
            };
            ThemeGearTransform.BeginAnimation(TranslateTransform.XProperty, slide);
        }
        else
        {
            // Stage 1: disable & fade out both pills first.
            SetPillsInteractive(false);
            var fade = new DoubleAnimation(HistoryPill.Opacity, 0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease };
            var fadeZoom = new DoubleAnimation(PreviewZoomPill.Opacity, 0.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease };
            fade.Completed += (_, _) =>
            {
                if (version != _toolbarAnimVersion || _historyPillVisible) return;
                HistoryPill.Visibility = Visibility.Collapsed;
                PreviewZoomPill.Visibility = Visibility.Collapsed;
                // Stage 2: once fully gone, slide three-dot menu left beside Open file.
                ThemeGearTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(targetGearX, dur) { EasingFunction = ease });
            };
            HistoryPill.BeginAnimation(OpacityProperty, fade);
            HistoryPillBlur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(HistoryPillBlur.Radius, 8.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            PreviewZoomPill.BeginAnimation(OpacityProperty, fadeZoom);
            PreviewZoomPillBlur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(PreviewZoomPillBlur.Radius, 8.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        }
    }

    private void UpdateHistoryPill(bool hasClips, bool animate)
    {
        if (_historyPillVisible == hasClips && animate)
        {
            UpdateHistoryButtons();
            return;
        }
        _historyPillVisible = hasClips;
        UpdateHistoryButtons();
        UpdateHistoryPillLayout(animate);
    }
}
