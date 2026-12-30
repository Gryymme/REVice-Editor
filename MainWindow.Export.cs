using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using REViceEditor.Export;

namespace REViceEditor;

public partial class MainWindow
{
    private readonly Dictionary<(string Path, long Bytes, long Written), SourceInfo> _exportMetadata = [];
    private readonly Dictionary<(string Path, long Bytes, long Written), Packet[]> _exportPackets = [];
    private string? _exportEncoders;
    private CancellationTokenSource? _exportInspection;
    private CancellationTokenSource? _exportJob;
    private SourceCut[]? _exportCuts;
    private ExportPlan? _displayedExportPlan;
    private string? _lastSavedExportPath;
    private bool _closeAfterExport;
    private bool _applyingExportSuggestion;

    internal ExportPlan? ActiveExportPlan => _displayedExportPlan;

    private void SetExportStatus(string message)
    {
        ExportStatusText.Text = message;
        ExportStatusText.Visibility = string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetOpenLocationVisible(string? savedPath)
    {
        _lastSavedExportPath = savedPath;
        ExportOpenLocationButton.Visibility = !string.IsNullOrEmpty(savedPath) && File.Exists(savedPath)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private async void InspectExportInputs()
    {
        CancelExportInspection();
        SetExportStatus("");
        SetOpenLocationVisible(null);
        ExportSizeText.Text = "Unavailable";
        SaveConfirmButton.IsEnabled = false;
        if (_clips.Count == 0)
        {
            SetExportStatus("Open a video to save.");
            return;
        }
        if (!ExportTools.Available)
        {
            SetExportStatus("Save needs ffmpeg.exe and ffprobe.exe beside the editor.");
            return;
        }

        var job = new CancellationTokenSource();
        _exportInspection = job;
        ExportSizeText.Text = "Inspecting sources…";
        string adjustFilter = AdjustmentFilters.Build(AdjustValues);
        string look = SelectedFilter;
        double intensity = CommittedFilterIntensity;
        var inputs = _clips.Select(clip => (clip.OriginalSource.LocalPath, clip.TrimStart, clip.TrimEnd, clip.Duration,
            clip.Crop, clip.Speed, clip.PreviewSourceInfo)).ToArray();
        var cuts = new List<SourceCut>();
        try
        {
            _exportEncoders ??= await ExportTools.RunAsync("ffmpeg", ["-hide_banner", "-encoders"], job.Token);
            foreach (var input in inputs)
            {
                var file = new FileInfo(input.LocalPath);
                var key = (file.FullName, file.Length, file.LastWriteTimeUtc.Ticks);
                if (!_exportMetadata.TryGetValue(key, out var source))
                {
                    source = input.PreviewSourceInfo is { } inspected &&
                        (inspected.Path, inspected.Bytes, inspected.LastWriteTicks) == key
                        ? inspected
                        : await Task.Run(() => ExportTools.ProbeAsync(file.FullName, job.Token), job.Token);
                    if (_exportMetadata.Count >= 32) _exportMetadata.Clear();
                    _exportMetadata[key] = source;
                }
                bool whole = input.TrimStart == 0 && input.TrimEnd == input.Duration;
                double end = input.TrimEnd == input.Duration ? source.Duration : input.TrimEnd;
                if (end <= input.TrimStart) throw new InvalidDataException("A trim is outside the original source duration.");
                Packet[]? packets = null;
                if ((!whole || source.Tracks.Any(track => track.Kind == "video" && track.Bitrate <= 0)) &&
                    !_exportPackets.TryGetValue(key, out packets))
                {
                    packets = await Task.Run(() => ExportTools.ProbePacketsAsync(file.FullName, job.Token), job.Token);
                    const int packetCacheLimit = 600_000;
                    if (_exportPackets.Count >= 6 || _exportPackets.Values.Sum(index => index.Length) + packets.Length > packetCacheLimit)
                        _exportPackets.Clear();
                    if (packets.Length <= packetCacheLimit) _exportPackets[key] = packets;
                }
                var cut = new SourceCut(source, input.TrimStart, end, whole, packets, adjustFilter, look, intensity, input.Crop, input.Speed);
                await Task.Run(cut.Prepare, job.Token);
                cuts.Add(cut);
            }
            if (_exportInspection != job) return;
            _exportCuts = [.. cuts];
            RefreshExportPlan();
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or InvalidDataException or System.Text.Json.JsonException)
        {
            if (_exportInspection != job) return;
            ExportSizeText.Text = "Unavailable";
            SetExportStatus(error.Message);
        }
        finally
        {
            if (_exportInspection == job) _exportInspection = null;
            job.Dispose();
        }
    }

    private void CancelExportInspection()
    {
        var inspection = _exportInspection;
        _exportInspection = null;
        inspection?.Cancel();
        _exportCuts = null;
        _displayedExportPlan = null;
    }

    private void OnExportSettingsChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_applyingExportSuggestion && SaveCodecCombo?.SelectedIndex == 4)
        {
            _applyingExportSuggestion = true;
            try
            {
                if (ReferenceEquals(sender, SaveCodecCombo))
                {
                    SaveResolutionCombo.SelectedIndex = 0;
                    SaveFrameRateCombo.SelectedIndex = 0;
                    SaveQualityCombo.SelectedIndex = 1;
                }
                else if (SaveResolutionCombo.SelectedIndex > 0 || SaveFrameRateCombo.SelectedIndex > 0 || SaveQualityCombo.SelectedIndex != 1)
                    SaveCodecCombo.SelectedIndex = 0;
            }
            finally { _applyingExportSuggestion = false; }
        }
        RefreshExportPlan();
    }

    private ExportSettings CurrentExportSettings()
    {
        bool custom = _selectedSaveQualityIndex == 1;
        int resolution = SaveResolutionCombo.SelectedIndex switch { 1 => 720, 2 => 1080, 3 => 1440, 4 => 2160, _ => 0 };
        string? rate = SaveFrameRateCombo.SelectedIndex switch
        {
            1 => "24", 2 => "30", 3 => "60", 4 => "24000/1001", 5 => "30000/1001", 6 => "60000/1001", _ => null
        };
        string? codec = SaveCodecCombo.SelectedIndex switch { 1 => "h264", 2 => "hevc", 3 => "vp9", _ => null };
        bool keepCompatibleVideo = custom && SaveCodecCombo.SelectedIndex == 4 && resolution == 0 && rate == null && SaveQualityCombo.SelectedIndex == 1;
        double effectiveVolume = IsAudioMuted ? 0.0 : Math.Clamp(AudioVolume / 100.0, 0.0, 1.0);

        string container = _exportCuts != null && _exportEncoders != null
            ? ExportPlanner.ChooseContainer(
                _exportCuts,
                custom,
                custom ? resolution : 0,
                custom ? rate : null,
                custom ? SaveQualityCombo.SelectedIndex : 1,
                custom ? codec : null,
                keepCompatibleVideo,
                effectiveVolume,
                AudioChannelMode,
                _exportEncoders)
            : SaveContainer.ToLowerInvariant();

        return custom
            ? new ExportSettings(container, true, resolution, rate, SaveQualityCombo.SelectedIndex, codec,
                KeepCompatibleVideo: keepCompatibleVideo,
                AudioVolume: effectiveVolume, AudioChannelMode: AudioChannelMode)
            : new ExportSettings(container, false, AudioVolume: effectiveVolume, AudioChannelMode: AudioChannelMode);
    }

    private void RefreshExportPlan()
    {
        if (_applyingExportSuggestion || _exportCuts == null || _exportEncoders == null || _exportJob != null) return;
        var plan = ExportPlanner.Create(_exportCuts, CurrentExportSettings(), _exportEncoders);
        _displayedExportPlan = plan;
        UpdateSaveFilenameDisplay();
        ExportSizeText.Text = plan.Size;
        SetExportStatus(plan.Blocked ?? "");
        SetOpenLocationVisible(null);
        SaveConfirmButton.IsEnabled = plan.Blocked == null;
    }

    private async void OnExportSaveClick(object sender, RoutedEventArgs e)
    {
        if (IsImageMode)
        {
            CommitInlineFilenameEdit();
            if (SaveImageCommand?.CanExecute(null) == true)
                SaveImageCommand.Execute(null);
            else if (SaveImageRequested == null)
                await SaveOpenPhotoAsync();
            SaveImageRequested?.Invoke(_saveBaseFileName, SaveImageExtension.ToLowerInvariant());
            return;
        }
        await ExportVideoAsync(launchClipClipGo: false, clipClipGoExePath: null);
    }

    private async void OnOpenClipClipGoClick(object sender, RoutedEventArgs e)
    {
        if (_exportJob != null) return;

        // Check for a usable ClipClipGO installation BEFORE showing a destination picker or starting export.
        string? exePath = ClipClipGoLauncher.FindExecutable();
        if (exePath == null)
        {
            SetOpenLocationVisible(null);
            try
            {
                ClipClipGoLauncher.OpenReleasesPage();
                SetExportStatus("ClipClipGO is not installed. Opened the Releases page in your browser — install it and click Open ClipClipGO again.");
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
            {
                SetExportStatus($"ClipClipGO is not installed, and Windows couldn't open the Releases page: {ClipClipGoLauncher.ReleasesUrl}");
            }
            return;
        }

        await ExportVideoAsync(launchClipClipGo: true, clipClipGoExePath: exePath);
    }

    private void OnExportOpenLocationClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_lastSavedExportPath) && File.Exists(_lastSavedExportPath))
            ClipClipGoLauncher.RevealFile(_lastSavedExportPath);
    }

    private async Task ExportVideoAsync(bool launchClipClipGo, string? clipClipGoExePath)
    {
        if (_exportJob != null) return;
        if (_displayedExportPlan is not { } plan || plan.Settings != CurrentExportSettings())
        {
            RefreshExportPlan();
            return;
        }
        if (plan.Blocked != null)
        {
            SetExportStatus(plan.Blocked);
            return;
        }

        CommitInlineFilenameEdit();
        string extension = plan.Settings.Container;
        string name = SaveBaseFileName;
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) name = "Video";
        var picker = new SaveFileDialog
        {
            Title = "Save video", FileName = name, DefaultExt = "." + extension,
            Filter = $"{extension.ToUpperInvariant()} video (*.{extension})|*.{extension}",
            OverwritePrompt = false, AddExtension = true
        };
        if (picker.ShowDialog(this) != true) return;
        string destination = picker.FileName;
        if (!string.Equals(Path.GetExtension(destination), "." + extension, StringComparison.OrdinalIgnoreCase) || File.Exists(destination))
        {
            SetExportStatus($"Choose a new .{extension} filename. Existing files are preserved.");
            return;
        }

        // Plan is computed and validated internally before Save is clicked; no second approval prompt.
        var job = new CancellationTokenSource();
        _exportJob = job;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        SetOpenLocationVisible(null);
        SetExportStatus("");
        ShowExportProgressModal(launchClipClipGo);
        SetExportOptionsEnabled(false);
        bool saved = false;
        try
        {
            var progress = new Progress<double>(value =>
            {
                if (_exportJob != job) return;
                ExportProgress.Value = value;
                if (!job.IsCancellationRequested)
                    ExportEtaText.Text = FormatRemainingTime(value, stopwatch.Elapsed);
            });
            await Task.Run(() => VideoExporter.SaveAsync(plan, destination, ((IProgress<double>)progress).Report, job.Token));
            saved = true;
            RecordSuccessfulSave(destination);
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested)
        {
            SetExportStatus("Export canceled. Your edit is ready to retry.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or InvalidDataException or System.Text.Json.JsonException)
        {
            SetExportStatus(error.Message);
        }
        finally
        {
            stopwatch.Stop();
            _exportJob = null;
            job.Dispose();
            HideExportProgressModal();
            SetExportOptionsEnabled(true);
        }

        if (_closeAfterExport)
        {
            _closeAfterExport = false;
            Close();
            return;
        }

        if (!saved) return;

        // Close both the progress pop-up (already hidden in finally) and Save Video dialog on any successful export.
        CloseSaveModal(animate: !launchClipClipGo);

        if (!launchClipClipGo)
        {
            SetPreviewStatus("Video saved.", transient: true);
            return;
        }

        try
        {
            ClipClipGoLauncher.Launch(clipClipGoExePath!, destination);
            SetPreviewStatus("Video saved and ClipClipGO opened.", transient: true);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            Trace.TraceWarning("ClipClipGO launch failed: {0}", error.Message);
            SetPreviewStatus("Video saved. ClipClipGO couldn't open.", revealPath: destination);
        }
    }

    internal void ShowExportProgressModal(bool forClipClipGo)
    {
        ExportProgress.Value = 0;
        ExportProgressSubtitleText.Visibility = forClipClipGo ? Visibility.Visible : Visibility.Collapsed;
        ExportEtaText.Text = "Estimating time remaining…";
        ExportCancelButton.IsEnabled = true;
        ExportProgressModalOverlay.Visibility = Visibility.Visible;
        ExportCancelButton.Focus();
    }

    internal void HideExportProgressModal()
    {
        ExportProgressModalOverlay.Visibility = Visibility.Collapsed;
        ExportCancelButton.IsEnabled = true;
    }

    internal static string FormatRemainingTime(double progress, TimeSpan elapsed)
    {
        if (progress < 0.03 || progress >= 1.0 || elapsed.TotalSeconds < 1.5)
            return "Estimating time remaining…";
        double remainingSeconds = elapsed.TotalSeconds * (1.0 - progress) / progress;
        if (!double.IsFinite(remainingSeconds) || remainingSeconds <= 0)
            return "Estimating time remaining…";
        int secs = Math.Max(1, (int)Math.Ceiling(remainingSeconds));
        if (secs >= 60)
        {
            int mins = (int)Math.Ceiling(secs / 60.0);
            return $"{mins} minute(s) remaining...";
        }
        return $"{secs} second(s) remaining...";
    }

    private void OnExportProgressOverlayClick(object sender, MouseButtonEventArgs e)
    {
        // Progress pop-up is modal; outside clicks must not dismiss it.
        e.Handled = true;
    }

    private void OnExportProgressCancelClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_exportJob is not { } job) return;
        ExportCancelButton.IsEnabled = false;
        ExportEtaText.Text = "Canceling export…";
        // Keep the progress pop-up visible until cancellation and partial-file cleanup finish in finally.
        job.Cancel();
    }

    private void SetExportOptionsEnabled(bool enabled)
    {
        SaveQualityGrid.IsEnabled = enabled;
        SaveCustomOptionsPanel.IsEnabled = enabled;
        SaveFilenameLink.IsEnabled = enabled;
        SaveFilenameTextBox.IsEnabled = enabled;
        OpenClipClipGoButton.IsEnabled = enabled;
        SaveConfirmButton.IsEnabled = enabled && _displayedExportPlan?.Blocked == null;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_exportJob is { } job)
        {
            e.Cancel = true;
            _closeAfterExport = true;
            job.Cancel();
        }
        base.OnClosing(e);
        if (!e.Cancel) CancelExportInspection();
    }
}
