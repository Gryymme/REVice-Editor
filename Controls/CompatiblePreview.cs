using System.Diagnostics;
using System.IO;
using REViceEditor.Export;

namespace REViceEditor.Controls;

/// <summary>Owns a disposable playback copy with AAC audio and the original encoded video.</summary>
internal sealed class CompatiblePreview : IDisposable
{
    private static readonly string FfmpegPath = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
    private readonly string _path;

    private CompatiblePreview(string path, double sourceRate = 1)
    {
        _path = path;
        SourceRate = sourceRate;
    }

    public static bool IsAvailable => File.Exists(FfmpegPath);
    public Uri PlaybackUri => new(_path);
    public double SourceRate { get; }

    public static async Task<CompatiblePreview> PrepareSpeedAsync(string original, double rate, int channels, CancellationToken token)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "preview-cache");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}.mp4");
        var preview = new CompatiblePreview(path, rate);
        string speed = ExportTools.Number(rate);
        try
        {
            var tempo = await ExportTools.AudioTempoFiltersAsync(rate, flushTail: false, token).ConfigureAwait(false);
            await ExportTools.RunAsync("ffmpeg", ["-nostdin", "-v", "error", "-n", "-filter_threads", "2",
                "-protocol_whitelist", "file", "-i", original, "-map", "0:V:0", "-map", "0:a:0?",
                "-vf", $"settb=AVTB,setpts=PTS/{speed},fps='clip(source_fps*{speed},3,60)',scale=960:540:force_original_aspect_ratio=decrease:force_divisible_by=2:reset_sar=1",
                "-c:v", "libx264", "-preset", "ultrafast", "-crf", "23", "-pix_fmt", "yuv420p", "-threads:v", "2",
                "-af", string.Join(',', tempo), "-c:a", "aac", "-ac", $"{channels}", "-b:a", "160k",
                "-map_metadata", "-1", "-map_chapters", "-1", path], token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return preview;
        }
        catch
        {
            preview.Dispose();
            throw;
        }
    }

    public static async Task<CompatiblePreview> PrepareAsync(string originalSourcePath, CancellationToken token, int audioChannels = 2, bool matroskaOnly = true)
    {
        token.ThrowIfCancellationRequested();
        string directory = Path.Combine(AppContext.BaseDirectory, "preview-cache");
        Directory.CreateDirectory(directory);
        string ext = matroskaOnly ? ".mkv" : Path.GetExtension(originalSourcePath).ToLowerInvariant() is ".mov" ? ".mov" : ".mp4";
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}{ext}");

        var startInfo = new ProcessStartInfo(FfmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        int channels = Math.Clamp(audioChannels, 1, 2);
        string bitrate = channels == 1 ? "128k" : "192k";
        var arguments = new List<string> { "-nostdin", "-v", "error", "-n", "-protocol_whitelist", "file" };
        if (matroskaOnly) arguments.AddRange(["-f", "matroska"]);
        arguments.AddRange(["-i", originalSourcePath, "-map", "0:V:0", "-map", "0:a:0", "-c:v", "copy", "-c:a", "aac", "-ac", $"{channels}", "-b:a", bitrate, path]);
        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        var preview = new CompatiblePreview(path);
        bool prepared = false;
        try
        {
            using var process = Process.Start(startInfo) ?? throw new IOException("Could not start FFmpeg.");
            var errors = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) when (process.HasExited) { }
                await process.WaitForExitAsync().ConfigureAwait(false);
                await errors.ConfigureAwait(false);
                throw;
            }

            string diagnostics = await errors.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0 || !File.Exists(path) || new FileInfo(path).Length == 0)
                throw new InvalidDataException($"FFmpeg exited with code {process.ExitCode}. {diagnostics.Trim()}");

            prepared = true;
            return preview;
        }
        finally
        {
            if (!prepared)
                preview.Dispose();
        }
    }

    public void Dispose() => _ = DeleteWhenReleasedAsync(_path);

    private static async Task DeleteWhenReleasedAsync(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Delete(path);
                return;
            }
            catch (IOException) when (attempt < 8)
            {
                // MediaElement.Close can return before the native player releases the file handle.
                await Task.Delay(125).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Could not remove the compatible preview: {0}", error.Message);
                return;
            }
        }
    }
}
