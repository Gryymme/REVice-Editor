using System.Diagnostics;
using System.IO;
using REViceEditor.Export;

namespace REViceEditor.Controls;

/// <summary>Owns a disposable media file used only for playback.</summary>
internal sealed class CompatiblePreview : IDisposable
{
    internal sealed record AudioTrack(int Index, int Number, int Count, int Channels);

    private static readonly string FfmpegPath = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
    private readonly string _path;

    private CompatiblePreview(string path, double sourceRate = 1, bool videoConverted = false)
    {
        _path = path;
        SourceRate = sourceRate;
        VideoConverted = videoConverted;
    }

    public static bool IsAvailable => File.Exists(FfmpegPath);
    public Uri PlaybackUri => new(_path);
    public double SourceRate { get; }
    public bool VideoConverted { get; }

    public static AudioTrack? FindPreferredAudioTrack(SourceInfo source)
    {
        var audio = source.Tracks.Where(track => track.Kind == "audio").ToArray();
        if (audio.Length == 0) return null;

        var preferred = audio.FirstOrDefault(track => track.IsDefault) ?? audio[0];
        return new AudioTrack(preferred.Index, Array.IndexOf(audio, preferred) + 1, audio.Length, preferred.Channels);
    }

    private static string AudioMap(AudioTrack? track, string fallback) =>
        track is null ? fallback : $"0:{track.Index}";

    public static async Task<CompatiblePreview> PrepareSpeedAsync(string original, double rate, int channels, CancellationToken token,
        AudioTrack? audioTrack = null)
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
                "-protocol_whitelist", "file", "-i", original, "-map", "0:V:0", "-map", AudioMap(audioTrack, "0:a:0?"),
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

    public static async Task<CompatiblePreview> PrepareAsync(string originalSourcePath, CancellationToken token,
        int? audioChannels = 2, bool matroskaOnly = true, AudioTrack? audioTrack = null, bool encodeVideo = false)
    {
        token.ThrowIfCancellationRequested();
        string directory = Path.Combine(AppContext.BaseDirectory, "preview-cache");
        Directory.CreateDirectory(directory);
        string ext = encodeVideo ? ".mp4" : matroskaOnly ? ".mkv" :
            Path.GetExtension(originalSourcePath).ToLowerInvariant() is ".mov" ? ".mov" : ".mp4";
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}{ext}");

        var arguments = new List<string> { "-nostdin", "-v", "error", "-n", "-protocol_whitelist", "file" };
        if (encodeVideo) arguments.AddRange(["-filter_threads", "2", "-threads", "4"]);
        arguments.AddRange(["-i", originalSourcePath, "-map", "0:V:0", "-map", AudioMap(audioTrack, "0:a:0?")]);
        if (encodeVideo)
        {
            arguments.AddRange(["-vf",
                "scale=w='min(iw,1280)':h='min(ih,720)':force_original_aspect_ratio=decrease:force_divisible_by=2:reset_sar=1",
                "-c:v", "libx264", "-preset", "ultrafast", "-crf", "23", "-pix_fmt", "yuv420p",
                "-threads:v", "4", "-fps_mode", "passthrough"]);
        }
        else
        {
            arguments.AddRange(["-c:v", "copy"]);
        }
        if (audioChannels is { } requestedChannels)
        {
            int channels = Math.Clamp(requestedChannels, 1, 2);
            string bitrate = channels == 1 ? "128k" : "192k";
            arguments.AddRange(["-c:a", "aac", "-ac", $"{channels}", "-b:a", bitrate]);
        }
        else
        {
            arguments.AddRange(["-c:a", "copy"]);
        }
        arguments.AddRange(["-map_metadata", "-1", "-map_chapters", "-1"]);
        arguments.Add(path);

        var preview = new CompatiblePreview(path, videoConverted: encodeVideo);
        try
        {
            await ExportTools.RunAsync("ffmpeg", arguments, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!File.Exists(path) || new FileInfo(path).Length == 0)
                throw new InvalidDataException("FFmpeg produced no preview media.");
            return preview;
        }
        catch
        {
            preview.Dispose();
            throw;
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
