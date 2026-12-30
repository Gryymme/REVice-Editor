using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace REViceEditor;

public enum EditorMode
{
    Empty,
    Image,
    Video
}

public partial class MainWindow
{
    public const string DefaultEditedSuffix = "_edited";

    public static readonly DependencyProperty EditorModeProperty =
        DependencyProperty.Register(
            nameof(EditorMode),
            typeof(EditorMode),
            typeof(MainWindow),
            new PropertyMetadata(EditorMode.Empty, OnEditorModePropertyChanged));

    public EditorMode EditorMode
    {
        get => (EditorMode)GetValue(EditorModeProperty);
        set => SetValue(EditorModeProperty, value);
    }

    public bool IsEmptyMode => EditorMode == EditorMode.Empty;
    public bool IsImageMode => EditorMode == EditorMode.Image;
    public bool IsVideoMode => EditorMode == EditorMode.Video;

    public string SaveDialogTitle => IsImageMode ? "Save Image" : "Save Video";
    public string SaveImageExtension { get; private set; } = "png";
    public string? ActiveImageSourcePath { get; private set; }

    public ICommand? OpenFileCommand { get; set; }
    public event EventHandler? OpenFileRequested;

    public ICommand? SaveImageCommand { get; set; }
    public event Action<string, string>? SaveImageRequested; // (baseFileName, extension without dot)

    public ICommand? ConvertFileCommand { get; set; }
    public event EventHandler? ConvertFileRequested;

    public event Action<EditorMode>? EditorModeChanged;

    private bool _applyingEditorMode;

    private static void OnEditorModePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MainWindow window && e.NewValue is EditorMode mode)
            window.ApplyEditorModeLayout(mode);
    }

    /// <summary>
    /// Switches the editor shell between Empty, Image, and Video modes.
    /// In Image mode, pass an optional ImageSource and/or file path to display in the preview area
    /// and seed the default lowercase _edited save filename.
    /// </summary>
    public void SetEditorMode(EditorMode mode, ImageSource? imageSource = null, string? imageSourcePath = null)
    {
        if (mode == EditorMode.Image)
        {
            if (imageSourcePath != null)
                SetImageSourcePath(imageSourcePath);
            if (imageSource != null)
                ShowImagePreview(imageSource);
        }
        else if (mode == EditorMode.Empty)
        {
            ClearImagePreview();
        }

        if (EditorMode != mode)
            EditorMode = mode;
        else
            ApplyEditorModeLayout(mode);
    }

    public void SetImageSourcePath(string? path)
    {
        ActiveImageSourcePath = path;
        if (!string.IsNullOrWhiteSpace(path))
        {
            string ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            if (!string.IsNullOrEmpty(ext))
                SaveImageExtension = ext;
            _userEditedSaveFileName = false;
            RefreshDefaultExportName();
        }
    }

    public void ShowImagePreview(ImageSource? source)
    {
        SamplePreviewImage.Source = source;
        SamplePreviewImage.Visibility = source != null ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(SamplePreviewImage, "Image preview");
    }

    public void ClearImagePreview()
    {
        ActiveImageSourcePath = null;
        if (_clips.Count == 0 && PopulatedPreviewLayer.Visibility != Visibility.Visible)
            SamplePreviewImage.Source = null;
        AutomationProperties.SetName(SamplePreviewImage, "Video preview frame");
    }

    private void ApplyEditorModeLayout(EditorMode mode)
    {
        if (_applyingEditorMode) return;
        _applyingEditorMode = true;
        try
        {
            bool isEmpty = mode == EditorMode.Empty;
            bool isImage = mode == EditorMode.Image;
            bool isVideo = mode == EditorMode.Video;

            // Editing panel visibility
            if (EmptyEditingPanelHost != null)
                EmptyEditingPanelHost.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
            if (SegmentedMenuTrack != null)
                SegmentedMenuTrack.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
            if (ToolPanelsHost != null)
                ToolPanelsHost.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;

            // Tab selector composition
            if (SegmentedMenuTabs != null)
                SegmentedMenuTabs.Columns = isImage ? 3 : 5;
            if (SegmentedMenuGrid != null)
                SegmentedMenuGrid.MinWidth = isImage ? 280 : 460;
            if (TabVideo != null)
                TabVideo.Visibility = isImage ? Visibility.Collapsed : Visibility.Visible;
            if (TabAudioCursorHost != null)
                TabAudioCursorHost.Visibility = isImage ? Visibility.Collapsed : Visibility.Visible;

            // Preview area
            if (isImage)
            {
                PopulatedPreviewLayer.Visibility = Visibility.Visible;
                EmptyStateLayer.Visibility = Visibility.Collapsed;
                SamplePreviewImage.Visibility = SamplePreviewImage.Source != null ? Visibility.Visible : Visibility.Collapsed;
                AutomationProperties.SetName(SamplePreviewImage, "Image preview");

                // Hide playback & timeline controls
                VideoToolPanel.Visibility = Visibility.Collapsed;
                AudioToolPanel.Visibility = Visibility.Collapsed;
                EmptyTimelineLayer.Visibility = Visibility.Collapsed;
                PopulatedTimelineLayer.Visibility = Visibility.Collapsed;
                TrimHandlesCanvas.Visibility = Visibility.Collapsed;
                PlayheadSlider.Visibility = Visibility.Collapsed;
                PlayheadSlider.IsEnabled = false;
                PlayPauseButton.IsEnabled = false;

                // Enable image-compatible editing controls
                TabAdjust.IsEnabled = true;
                TabFilters.IsEnabled = true;
                TabCrop.IsEnabled = true;
                TabAudio.IsEnabled = false;
                CancelButton.IsEnabled = true;
                DoneButton.IsEnabled = true;
                SetValue(HasTimelineClipsPropertyKey, false);

                // Default to Adjust tab in image mode
                if (_selectedSegmentIndex is not (2 or 3 or 4))
                {
                    TabAdjust.IsChecked = true;
                    _selectedSegmentIndex = 2;
                    SetActivePanelImmediate(2);
                }
                else
                {
                    SetActivePanelImmediate(_selectedSegmentIndex);
                }
                UpdateSegmentIndicator(animate: false);
                Dispatcher.BeginInvoke(() => UpdateSegmentIndicator(animate: false));
                UpdateHistoryPill(hasClips: true, animate: _isLoaded);
            }
            else if (isEmpty)
            {
                ResetPreviewZoom();
                PopulatedPreviewLayer.Visibility = Visibility.Collapsed;
                EmptyStateLayer.Visibility = Visibility.Visible;
                EmptyTimelineLayer.Visibility = Visibility.Collapsed;
                PopulatedTimelineLayer.Visibility = Visibility.Collapsed;
                TrimHandlesCanvas.Visibility = Visibility.Collapsed;
                PlayheadSlider.Visibility = Visibility.Collapsed;
                PlayheadSlider.IsEnabled = false;
                PlayPauseButton.IsEnabled = false;
                TabAudio.IsEnabled = TabAdjust.IsEnabled = TabFilters.IsEnabled = TabCrop.IsEnabled = false;
                CancelButton.IsEnabled = false;
                DoneButton.IsEnabled = false;
                SetValue(HasTimelineClipsPropertyKey, false);
                UpdateHistoryPill(hasClips: false, animate: _isLoaded);
            }
            else if (isVideo)
            {
                AutomationProperties.SetName(SamplePreviewImage, "Video preview frame");
                // Default to Video tab when entering video mode
                if (TabVideo != null)
                    TabVideo.IsChecked = true;
                _selectedSegmentIndex = 0;
                SetActivePanelImmediate(0);
                UpdateSegmentIndicator(animate: false);
                Dispatcher.BeginInvoke(() => UpdateSegmentIndicator(animate: false));
            }

            // Sync Save dialog mode-specific chrome if already open or before opening
            ApplySaveModalModeChrome();
            if (MainMenuPopupOverlay.Visibility == Visibility.Visible)
                SyncMenuHistoryAndAppearance();

            EditorModeChanged?.Invoke(mode);
        }
        finally
        {
            _applyingEditorMode = false;
        }
    }

    private void ApplySaveModalModeChrome()
    {
        bool isImage = IsImageMode;
        if (SaveModalTitleText != null)
            SaveModalTitleText.Text = SaveDialogTitle;
        if (SaveQualitySelectorBorder != null)
            SaveQualitySelectorBorder.Visibility = isImage ? Visibility.Collapsed : Visibility.Visible;
        if (SaveCustomOptionsPanel != null)
            SaveCustomOptionsPanel.Visibility = !isImage && _selectedSaveQualityIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        if (SaveFilenameLabelText != null)
            SaveFilenameLabelText.Text = isImage ? "Save image as:" : "Save video as:";
        if (SaveClipClipGoRow != null)
            SaveClipClipGoRow.Visibility = isImage ? Visibility.Collapsed : Visibility.Visible;
        if (SaveEstimatedSizeRow != null)
            SaveEstimatedSizeRow.Visibility = isImage ? Visibility.Collapsed : Visibility.Visible;
        if (isImage && ExportStatusText != null)
            ExportStatusText.Visibility = Visibility.Collapsed;
        if (isImage && ExportOpenLocationButton != null)
            ExportOpenLocationButton.Visibility = Visibility.Collapsed;
        if (SaveConfirmButton != null)
        {
            AutomationProperties.SetName(SaveConfirmButton, isImage ? "Save image" : "Save video");
            if (isImage) SaveConfirmButton.IsEnabled = true;
        }
    }

    private (int SlotIndex, int TotalSlots) GetSegmentIndicatorPosition()
    {
        if (IsImageMode)
        {
            int slot = _selectedSegmentIndex switch
            {
                3 => 1,
                4 => 2,
                _ => 0
            };
            return (slot, 3);
        }
        return (Math.Clamp(_selectedSegmentIndex, 0, 4), 5);
    }

    private void TriggerConvertFileFromMenu()
    {
        if (ConvertFileCommand?.CanExecute(null) == true)
        {
            ConvertFileCommand.Execute(null);
            return;
        }
        if (ConvertFileRequested != null)
        {
            ConvertFileRequested.Invoke(this, EventArgs.Empty);
            return;
        }
        string? sourcePath = IsImageMode ? ActiveImageSourcePath : _selectedClip?.OriginalSource.LocalPath;
        if (string.IsNullOrEmpty(sourcePath)) return;

        string? exePath = REViceEditor.Export.ClipClipGoLauncher.FindExecutable();
        if (exePath == null)
        {
            try
            {
                REViceEditor.Export.ClipClipGoLauncher.OpenReleasesPage();
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
                SetPreviewStatus($"ClipClipGO is not installed. Visit {REViceEditor.Export.ClipClipGoLauncher.ReleasesUrl}");
            }
            return;
        }

        try
        {
            REViceEditor.Export.ClipClipGoLauncher.Launch(exePath, sourcePath);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            SetPreviewStatus($"Could not launch ClipClipGO: {error.Message}");
        }
    }
}
