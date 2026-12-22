using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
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
    private string? _alternateContainer;
    private bool _closeAfterExport;
    private bool _applyingExportSuggestion;

    private async void InspectExportInputs()
    {
        CancelExportInspection();
        ExportStatusText.Text = "";
        ExportPlanText.Text = "";
        ExportSizeText.Text = "Unavailable";
        ExportAlternativeButton.Visibility = Visibility.Collapsed;
        SaveConfirmButton.IsEnabled = false;
        if (_clips.Count == 0)
        {
            ExportPlanText.Text = "Open a video to save.";
            return;
        }
        if (IsAudioMuted || Math.Abs(AudioVolume - 100) > .001 || AudioChannelMode != "Default" ||
            AdjustValues.Values.Any(value => Math.Abs(value) > .001) || SelectedFilter != "ORIGINAL" ||
            SelectedCropPreset is not ("FREE" or "ORIGINAL"))
        {
            ExportPlanText.Text = "This export supports trimming. Reset the audio, adjustment, filter, and crop options to save the timeline.";
            return;
        }
        if (!ExportTools.Available)
        {
            ExportPlanText.Text = "Save needs ffmpeg.exe and ffprobe.exe beside the editor.";
            return;
        }

        var job = new CancellationTokenSource();
        _exportInspection = job;
        ExportSizeText.Text = "Inspecting sources…";
        var inputs = _clips.Select(clip => (clip.OriginalSource.LocalPath, clip.TrimStart, clip.TrimEnd, clip.Duration)).ToArray();
        var cuts = new List<SourceCut>();
        try
        {
            _exportEncoders ??= await ExportTools.RunAsync("ffmpeg", ["-hide_banner", "-encoders"], job.Token);
            foreach (var input in inputs)
            {
                var file = new FileInfo(input.LocalPath);
                var key = (file.FullName, file.Length, file.LastWriteTimeUtc.Ticks);
                if (!_exportMetadata.TryGetValue(key, out var source))
                    _exportMetadata[key] = source = await Task.Run(() => ExportTools.ProbeAsync(file.FullName, job.Token), job.Token);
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
                var cut = new SourceCut(source, input.TrimStart, end, whole, packets);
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
            ExportPlanText.Text = error.Message;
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
        int resolution = SaveResolutionCombo.SelectedIndex switch { 1 => 720, 2 => 1080, 3 => 1440, 4 => 2160, _ => 0 };
        string? rate = SaveFrameRateCombo.SelectedIndex switch
        {
            1 => "24", 2 => "30", 3 => "60", 4 => "24000/1001", 5 => "30000/1001", 6 => "60000/1001", _ => null
        };
        string? codec = SaveCodecCombo.SelectedIndex switch { 1 => "h264", 2 => "hevc", 3 => "vp9", _ => null };
        return _selectedSaveQualityIndex == 0
            ? new ExportSettings(SaveContainer.ToLowerInvariant(), false)
            : new ExportSettings(SaveContainer.ToLowerInvariant(), true, resolution, rate, SaveQualityCombo.SelectedIndex, codec,
                KeepCompatibleVideo: SaveCodecCombo.SelectedIndex == 4 && resolution == 0 && rate == null && SaveQualityCombo.SelectedIndex == 1);
    }

    private void RefreshExportPlan()
    {
        if (_applyingExportSuggestion || _exportCuts == null || _exportEncoders == null || _exportJob != null) return;
        var plan = ExportPlanner.Create(_exportCuts, CurrentExportSettings(), _exportEncoders);
        _displayedExportPlan = plan;
        _alternateContainer = null;
        if (!plan.Settings.Custom && (plan.NeedsApproval || plan.Blocked != null))
        {
            _alternateContainer = new[] { "mkv", "mp4", "mov" }.Where(c => c != plan.Settings.Container)
                .FirstOrDefault(c =>
                {
                    var candidate = ExportPlanner.Create(_exportCuts, new ExportSettings(c, false), _exportEncoders);
                    return candidate.Blocked == null && !candidate.NeedsApproval && candidate.Chapters.Length >= plan.Chapters.Length;
                });
        }

        var notes = new List<string>();
        if (plan.Converts)
        {
            string action = plan.Cuts.Length > 1 ? "High-quality join" : "High-quality export";
            notes.Add(plan.Settings.Custom ? plan.Suggestion : $"{action} · {plan.Suggestion}");
            notes.AddRange(plan.Streams.Select(StreamDescription));
        }
        else notes.Add($"Copies {plan.Streams.Length} original track(s) over {plan.Duration:F2} seconds with source timing.");
        if (plan.Chapters.Length > 0) notes.Add($"Preserves {plan.Chapters.Length} chapter(s) on the edited timeline.");
        if (plan.ReviewNotice.Length > 0) notes.Add(plan.ReviewNotice);
        ExportPlanText.Text = plan.Blocked ?? string.Join("\n", notes);
        ExportSizeText.Text = plan.Size;
        ExportAlternativeButton.Visibility = _alternateContainer != null ? Visibility.Visible : Visibility.Collapsed;
        if (_alternateContainer is { } alternate)
            ExportAlternativeButton.Content = $"Use {alternate.ToUpperInvariant()} to copy streams";
        SaveConfirmButton.IsEnabled = plan.Blocked == null;
    }

    private static string StreamDescription(StreamPlan stream) => stream.Copy
        ? $"Track {stream.Track + 1} {stream.Kind}: copy {stream.InputCodec}"
        : $"Track {stream.Track + 1} {stream.Kind}: encode as {stream.Codec.ToUpperInvariant()} because {stream.Reason}.";

    private void OnExportAlternativeClick(object sender, RoutedEventArgs e)
    {
        if (_alternateContainer is { } container)
            (container == "mkv" ? ContainerMkvTab : container == "mov" ? ContainerMovTab : ContainerMp4Tab).IsChecked = true;
    }

    private async void OnExportSaveClick(object sender, RoutedEventArgs e)
    {
        if (_exportJob != null || _displayedExportPlan is not { } plan || plan.Blocked != null) return;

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
            ExportStatusText.Text = $"Choose a new .{extension} filename. Existing files are preserved.";
            return;
        }

        if (plan.NeedsApproval)
        {
            string summary = string.Join("\n", plan.Streams.Select(StreamDescription));
            if (plan.Streams.Any(s => !s.Copy && s.Kind == "video")) summary += "\n" + plan.Suggestion;
            foreach (var audio in plan.Streams.Where(s => !s.Copy && s.Kind == "audio"))
                summary += $"\nTrack {audio.Track + 1} output: {audio.Codec.ToUpperInvariant()}, {audio.Channels} channels ({audio.Layout}), {audio.SampleRate} Hz, {ExportPlanner.AudioDescription(audio)}.";
            if (plan.Chapters.Length > 0) summary += $"\nPreserves {plan.Chapters.Length} chapter(s).";
            if (plan.ReviewNotice.Length > 0) summary += "\n" + plan.ReviewNotice;
            summary += $"\n\nOutput: {extension.ToUpperInvariant()}, {plan.Duration:F2} seconds\nEstimated file size: {plan.Size}\n\nApprove this plan and save?";
            if (MessageBox.Show(this, summary, "Approve export", MessageBoxButton.YesNo, MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;
        }

        var job = new CancellationTokenSource();
        _exportJob = job;
        ExportProgress.Value = 0;
        ExportProgress.Visibility = Visibility.Visible;
        ExportStatusText.Text = "Saving…";
        SetExportOptionsEnabled(false);
        bool saved = false;
        try
        {
            var progress = new Progress<double>(value =>
            {
                if (_exportJob == job) ExportProgress.Value = value;
            });
            await Task.Run(() => VideoExporter.SaveAsync(plan, destination, ((IProgress<double>)progress).Report, job.Token));
            saved = true;
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested)
        {
            ExportStatusText.Text = "Export canceled. Your edit is ready to retry.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or InvalidDataException or System.Text.Json.JsonException)
        {
            ExportStatusText.Text = error.Message;
        }
        finally
        {
            _exportJob = null;
            job.Dispose();
            SetExportOptionsEnabled(true);
            ExportProgress.Visibility = Visibility.Collapsed;
        }

        if (_closeAfterExport)
        {
            _closeAfterExport = false;
            Close();
        }
        else if (saved)
        {
            CloseSaveModal();
            SetPreviewStatus("Video saved.");
        }
    }

    private void SetExportOptionsEnabled(bool enabled)
    {
        SaveQualityGrid.IsEnabled = enabled;
        SaveContainerGrid.IsEnabled = enabled;
        SaveCustomOptionsPanel.IsEnabled = enabled;
        SaveFilenameLink.IsEnabled = enabled;
        SaveFilenameTextBox.IsEnabled = enabled;
        ExportAlternativeButton.IsEnabled = enabled;
        SaveConfirmButton.IsEnabled = enabled;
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
