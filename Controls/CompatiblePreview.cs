using System.Diagnostics;
using System.IO;

namespace REViceEditor.Controls;

/// <summary>Owns a disposable playback copy with AAC audio and the original encoded video.</summary>
internal sealed class CompatiblePreview : IDisposable
{
    private static readonly string FfmpegPath = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
    private readonly string _path;

    private CompatiblePreview(string path) => _path = path;

    public static bool IsAvailable => File.Exists(FfmpegPath);
    public Uri PlaybackUri => new(_path);

    public static async Task<CompatiblePreview> PrepareAsync(string originalSourcePath, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string directory = Path.Combine(AppContext.BaseDirectory, "preview-cache");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}.mkv");

        var startInfo = new ProcessStartInfo(FfmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        string[] arguments =
        [
            "-nostdin", "-v", "error", "-n",
            "-protocol_whitelist", "file", "-f", "matroska", "-i", originalSourcePath,
            "-map", "0:V:0", "-map", "0:a:0",
            "-c:v", "copy", "-c:a", "aac", "-ac", "2", "-b:a", "192k", path
        ];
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
