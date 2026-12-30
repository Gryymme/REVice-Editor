using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using REViceEditor.Controls;
using REViceEditor.Export;

namespace REViceEditor;

public partial class MainWindow
{
    private PhotoDocument? _photo;
    private CropState _photoCrop = CropState.Default;
    private CancellationTokenSource? _photoOpenJob;
    private CancellationTokenSource? _photoAdjustJob;
    private string? _desiredPhotoGrade;
    private string? _shownPhotoGrade;

    private bool HasPreviewMedia => _photo != null || _activeClip != null;
    private bool HasPhotoEdits => _photoCrop.IsEdited || AdjustValues.Values.Any(value => value != 0) ||
        FilterLooks.IsApplied(SelectedFilter, CommittedFilterIntensity);

    private async Task OpenPhotoAsync(string path)
    {
        CancelCandidate(replacing: true);
        using var job = new CancellationTokenSource();
        _photoOpenJob = job;
        SetValue(IsInitialVideoLoadingPropertyKey, _clips.Count == 0 && !IsImageMode);
        UpdateVideoLoadingLock();
        SetPreviewStatus("Opening image…");
        try
        {
            var photo = await Task.Run(() => PhotoDocument.Open(path, job.Token), job.Token);
            if (_photoOpenJob != job) return;

            CancelCropGestures();
            CloseCustomCropModal(animate: false);
            CancelStripScrub();
            CancelAudioChannelPreview();
            SetPreviewPlaying(false);
            ReleaseCurrentPlayer();
            ClearPhotoDocument();
            _clips.Clear();
            _selectedClip = null;
            _editedPlayhead = 0;
            RebuildTimeline();
            ResetProjectAdjustments();
            ResetProjectFilters();
            PresentPhoto(photo, CropState.Default);
            ResetHistory();
            SetPreviewStatus(photo.FrameCount > 1 ? "Showing the first image in this file." : "", transient: photo.FrameCount > 1);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception error) when (IsPhotoIoError(error))
        {
            if (_photoOpenJob == job)
                SetPreviewStatus("Couldn’t open the image. Check the file or install a Windows image codec for its format.");
            Trace.TraceWarning("Could not open image: {0}", error.Message);
        }
        finally
        {
            if (_photoOpenJob == job)
            {
                _photoOpenJob = null;
                SetValue(IsInitialVideoLoadingPropertyKey, false);
                UpdateVideoLoadingLock();
            }
        }
    }

    private void PresentPhoto(PhotoDocument photo, CropState crop)
    {
        _photo = photo;
        _photoCrop = crop;
        _showCropPlaybackFrame = false;
        ResetPreviewZoom();
        SetFilterSampleTiles(false);
        SetEditorMode(EditorMode.Image, photo.Preview, photo.Path);
        UpdatePreviewBoxSize();
        RefreshDefaultExportName();
        RefreshAdjustedPreview();
    }

    private void ClearPhotoDocument()
    {
        CancelPhotoAdjustment();
        _desiredPhotoGrade = null;
        _shownPhotoGrade = null;
        if (_photo != null) ShowImagePreview(null);
        _photo = null;
        _photoCrop = CropState.Default;
        ClearImagePreview();
    }

    private void CancelPhotoAdjustment()
    {
        var job = _photoAdjustJob;
        _photoAdjustJob = null;
        job?.Cancel();
    }

    private void RefreshPhotoAdjustment(PhotoDocument photo)
    {
        string? liveName = !_filterIntensityDrag && _liveVideoRulerValue.HasValue ? SelectedAdjust : null;
        string grade = AdjustmentFilters.Build(AdjustValues, liveName, _liveVideoRulerValue.GetValueOrDefault());
        _desiredPhotoGrade = grade;
        if (grade.Length == 0 || !ExportTools.FfmpegAvailable)
        {
            CancelPhotoAdjustment();
            if (_shownPhotoGrade != "")
            {
                _shownPhotoGrade = "";
                ShowImagePreview(photo.Preview);
            }
            SetAdjustedPreviewNotice(grade.Length > 0 ? "Adjusted preview requires FFmpeg." : null);
            RefreshFilterTiles();
            return;
        }
        if (_photoAdjustJob == null && _shownPhotoGrade != grade)
            _ = RenderPhotoAdjustmentAsync(photo, grade);
        RefreshFilterTiles();
    }

    private async Task RenderPhotoAdjustmentAsync(PhotoDocument photo, string grade)
    {
        using var job = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        _photoAdjustJob = job;
        BitmapSource? image = null;
        try
        {
            image = await Task.Run(() => photo.AdjustPreviewAsync(grade, job.Token), job.Token);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception error) when (IsPhotoIoError(error))
        {
            Trace.TraceWarning("Could not render image preview: {0}", error.Message);
        }

        if (_photoAdjustJob != job || _photo != photo) return;
        _photoAdjustJob = null;
        if (image != null && _desiredPhotoGrade is { Length: > 0 })
        {
            ShowImagePreview(image);
            _shownPhotoGrade = grade;
            SetAdjustedPreviewNotice(null);
        }
        else if (grade == _desiredPhotoGrade)
        {
            SetAdjustedPreviewNotice("Couldn’t render the image adjustments.");
        }

        if (grade != _desiredPhotoGrade) RefreshPhotoAdjustment(photo);
        else RefreshFilterTiles();
    }

    private void PreparePhotoSave()
    {
        if (_photo == null) return;
        var format = _photo.SaveFormat(HasPhotoEdits);
        SaveImageExtension = format.Extension;
        UpdateSaveFilenameDisplay();
        string notice = format.Notice ?? "";
        if (_photo.HighPrecision && PhotoDocument.NeedsEffects(AdjustmentFilters.Build(AdjustValues),
                _photoCrop, SelectedFilter, CommittedFilterIntensity))
            notice = string.Join(" ", new[] { notice, "These effects will render at 8 bits per color channel." }
                .Where(text => text.Length > 0));
        SetExportStatus(notice);
    }

    private async Task SaveOpenPhotoAsync()
    {
        if (_photo is not { } photo || _exportJob != null) return;
        bool edits = HasPhotoEdits;
        string grade = AdjustmentFilters.Build(AdjustValues);
        var crop = _photoCrop;
        string look = SelectedFilter;
        double intensity = CommittedFilterIntensity;
        if (!ExportTools.FfmpegAvailable && PhotoDocument.NeedsEffects(grade, crop, look, intensity))
        {
            SetExportStatus("Save needs ffmpeg.exe beside the editor to render these image edits.");
            return;
        }
        var format = photo.SaveFormat(edits);
        var picker = new SaveFileDialog
        {
            Title = "Save image", FileName = SaveBaseFileName,
            DefaultExt = "." + format.Extension, Filter = $"Image (*.{format.Extension})|*.{format.Extension}",
            OverwritePrompt = false, AddExtension = true
        };
        if (picker.ShowDialog(this) != true) return;
        string destination = picker.FileName;
        if (!Path.GetExtension(destination).Equals("." + format.Extension, StringComparison.OrdinalIgnoreCase) || File.Exists(destination))
        {
            SetExportStatus($"Choose a new .{format.Extension} filename. Existing files are preserved.");
            return;
        }

        using var job = new CancellationTokenSource();
        _exportJob = job;
        SetExportStatus("Saving image…");
        SetExportOptionsEnabled(false);
        bool saved = false;
        try
        {
            await Task.Run(() => photo.SaveAsync(destination, edits, grade, crop, look, intensity, job.Token));
            saved = true;
            RecordSuccessfulSave(destination);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested)
        {
            SetExportStatus("Image save canceled.");
        }
        catch (Exception error) when (IsPhotoIoError(error))
        {
            Trace.TraceWarning("Could not save image: {0}", error.Message);
            SetExportStatus(error is IOException ? error.Message : "Couldn’t save the image with the selected format.");
        }
        finally
        {
            _exportJob = null;
            SetExportOptionsEnabled(true);
            SaveConfirmButton.IsEnabled = true;
        }

        if (_closeAfterExport)
        {
            _closeAfterExport = false;
            Close();
        }
        else if (saved)
        {
            CloseSaveModal();
            SetPreviewStatus("Image saved.", transient: true);
        }
    }

    private static bool IsPhotoIoError(Exception error) => error is IOException or InvalidDataException or
        FormatException or NotSupportedException or InvalidOperationException or ArgumentException or
        UnauthorizedAccessException or Win32Exception or System.Runtime.InteropServices.COMException;
}
