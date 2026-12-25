using System.Diagnostics;
using System.IO;
using System.Text;

namespace REViceEditor.Export;

internal static class VideoExporter
{
    internal static async Task SaveAsync(ExportPlan plan, string destination, Action<double> progress, CancellationToken token)
    {
        if (plan.Blocked != null) throw new InvalidOperationException(plan.Blocked);
        if (File.Exists(destination)) throw new IOException("Choose a new output filename. Existing files are preserved.");
        string directory = Path.Combine(Path.GetDirectoryName(destination)!, $".revice-{Guid.NewGuid():N}");
        string output = Path.Combine(directory, $"result.{plan.Settings.Container}");
        var inputs = new List<FileStream>();
        try
        {
            foreach (var cut in plan.Cuts.DistinctBy(cut => cut.Source.Path, StringComparer.OrdinalIgnoreCase))
            {
                token.ThrowIfCancellationRequested();
                var source = cut.Source;
                var file = File.Open(source.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
                inputs.Add(file);
                if (file.Length != source.Bytes || File.GetLastWriteTimeUtc(source.Path).Ticks != source.LastWriteTicks)
                    throw new IOException("An original source changed after inspection. Reopen Save Video to review an updated plan.");
            }
            Directory.CreateDirectory(directory);
            string? chapterFile = await WriteChaptersAsync(plan.Chapters, directory, token).ConfigureAwait(false);
            double completed = 0;
            var manifest = new StringBuilder("ffconcat version 1.0\n");
            for (int i = 0; i < plan.Cuts.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var cut = plan.Cuts[i];
                var tempo = plan.Streams.Any(stream => stream.Kind == "audio" && !stream.Copy)
                    ? await ExportTools.AudioTempoFiltersAsync(cut.Speed, flushTail: true, token).ConfigureAwait(false) : [];
                string name = $"segment-{i}.{plan.Settings.Container}";
                string path = plan.Cuts.Length == 1 ? output : Path.Combine(directory, name);
                var args = CommonArguments();
                args.AddRange(["-protocol_whitelist", "file", "-i", cut.Source.Path]);
                MapChapters(args, plan.Cuts.Length == 1 ? chapterFile : null);
                bool packetCut = !cut.Whole && plan.Streams.Any(s => s.Copy);
                if (!cut.Whole && !packetCut && cut.Speed == 1)
                {
                    if (cut.In > 0) args.AddRange(["-ss", ExportTools.Number(cut.In)]);
                    args.AddRange(["-t", ExportTools.Number(cut.SourceLength)]);
                }

                foreach (var stream in plan.Streams)
                    args.AddRange(["-map", $"0:{cut.Source.Tracks[stream.Track].Index}"]);
                args.AddRange(["-map_metadata", "0", "-c", "copy"]);
                foreach (var stream in plan.Streams)
                {
                    if (stream.Copy && packetCut) ConfigurePacketCut(args, stream, cut);
                    if (!stream.Copy) ConfigureEncoder(args, stream, plan.Video, plan.Settings, cut, packetCut || cut.Speed != 1, tempo);
                    if (stream.Language.Length > 0) args.AddRange([$"-metadata:s:{stream.Track}", $"language={stream.Language}"]);
                    if (stream.Title.Length > 0) args.AddRange([$"-metadata:s:{stream.Track}", $"title={stream.Title}"]);
                }

                if (packetCut) args.AddRange(["-avoid_negative_ts", "disabled"]);
                args.Add(path);
                double baseTime = completed;
                await ExportTools.RunAsync("ffmpeg", args, token,
                    elapsed => progress(.90 * Math.Clamp((baseTime + elapsed) / plan.Duration, 0, 1))).ConfigureAwait(false);
                if (!cut.Whole && plan.Streams.Any(s => s.Copy))
                    await VerifyRetainedPacketsAsync(cut, plan.Streams, path, token).ConfigureAwait(false);

                completed += cut.Length;
                manifest.AppendLine($"file '{name}'");
                manifest.AppendLine($"duration {ExportTools.Number(cut.Length)}");
            }

            if (plan.Cuts.Length > 1)
            {
                string list = Path.Combine(directory, "segments.ffconcat");
                await File.WriteAllTextAsync(list, manifest.ToString(), new UTF8Encoding(false), token).ConfigureAwait(false);
                var args = CommonArguments();
                args.AddRange(["-protocol_whitelist", "file", "-f", "concat", "-safe", "1", "-auto_convert", "0", "-i", list]);
                MapChapters(args, chapterFile);
                args.AddRange(["-map", "0", "-c", "copy", output]);
                await ExportTools.RunAsync("ffmpeg", args, token,
                    elapsed => progress(.90 + .09 * Math.Clamp(elapsed / plan.Duration, 0, 1))).ConfigureAwait(false);
            }

            var result = await ExportTools.ProbeAsync(output, token).ConfigureAwait(false);
            if (result.Tracks.Length != plan.Streams.Length)
                throw new IOException("The output is missing a planned track.");
            if (result.Chapters.Length != plan.Chapters.Length || plan.Chapters.Where((chapter, i) =>
                Math.Abs(chapter.Start - result.Chapters[i].Start) > .001 || Math.Abs(chapter.End - result.Chapters[i].End) > .001 ||
                chapter.Title != result.Chapters[i].Title).Any())
                throw new IOException("The output could not preserve the planned chapters. No output was saved.");
            foreach (var stream in plan.Streams.Where(stream => stream.Copy))
            {
                var source = plan.Cuts[0].Source.Tracks[stream.Track];
                var saved = result.Tracks[stream.Track];
                if (saved.Kind != source.Kind || saved.Codec != source.Codec || saved.Width != source.Width || saved.Height != source.Height ||
                    saved.Channels != source.Channels || saved.SampleRate != source.SampleRate ||
                    source.Layout.Length > 0 && saved.Layout != source.Layout || source.Transfer.Length > 0 && saved.Transfer != source.Transfer ||
                    Math.Abs(saved.Rotation - source.Rotation) > .1)
                    throw new IOException($"Track {stream.Track + 1} did not retain its original format or metadata. No output was saved.");
            }
            foreach (var stream in plan.Streams.Where(stream => !stream.Copy))
            {
                var saved = result.Tracks[stream.Track];
                bool matches = stream.Kind == "video"
                    ? saved.Width == plan.Video.Width && saved.Height == plan.Video.Height
                    : saved.Channels == stream.Channels && saved.SampleRate == stream.SampleRate &&
                      (stream.Layout.Length == 0 || saved.Layout == stream.Layout);
                if (saved.Codec != stream.Codec || !matches)
                    throw new IOException($"Track {stream.Track + 1} did not match the approved output settings. No output was saved.");
            }
            double frame = ExportTools.Rate(plan.Video.Rate);
            double tolerance = Math.Max(.065, frame > 0 ? 2 / frame : .065);
            if (Math.Abs(result.Duration - plan.Duration) > tolerance)
                throw new IOException($"The output duration ({result.Duration:F3}s) does not match the plan ({plan.Duration:F3}s).");
            token.ThrowIfCancellationRequested();
            File.Move(output, destination, overwrite: false);
            progress(1);
        }
        finally
        {
            foreach (var file in inputs) file.Dispose();
            try
            {
                if (Directory.Exists(directory))
                {
                    foreach (string path in Directory.EnumerateFiles(directory)) File.Delete(path);
                    Directory.Delete(directory);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Could not remove the export staging directory: {0}", error.Message);
            }
        }
    }

    private static List<string> CommonArguments() =>
        ["-nostdin", "-hide_banner", "-loglevel", "error", "-n", "-filter_threads", "2", "-progress", "pipe:1", "-nostats"];

    private static async Task<string?> WriteChaptersAsync(ExportChapter[] chapters, string directory, CancellationToken token)
    {
        if (chapters.Length == 0) return null;
        var metadata = new StringBuilder(";FFMETADATA1\n");
        foreach (var chapter in chapters)
        {
            metadata.Append("[CHAPTER]\nTIMEBASE=1/1000000\nSTART=").Append((long)Math.Round(chapter.Start * 1_000_000))
                .Append("\nEND=").Append((long)Math.Round(chapter.End * 1_000_000)).Append('\n');
            if (chapter.Title.Length == 0) continue;
            metadata.Append("title=");
            foreach (char character in chapter.Title.Replace("\r\n", "\n").Replace('\r', '\n'))
            {
                if (character is '\\' or '=' or ';' or '#' or '\n') metadata.Append('\\');
                metadata.Append(character);
            }
            metadata.Append('\n');
        }
        string path = Path.Combine(directory, "chapters.ffmeta");
        await File.WriteAllTextAsync(path, metadata.ToString(), new UTF8Encoding(false), token).ConfigureAwait(false);
        return path;
    }

    private static void MapChapters(List<string> args, string? chapterFile)
    {
        if (chapterFile != null) args.AddRange(["-f", "ffmetadata", "-i", chapterFile]);
        args.AddRange(["-map_chapters", chapterFile == null ? "-1" : "1"]);
    }

    private static void ConfigurePacketCut(List<string> args, StreamPlan stream, SourceCut cut)
    {
        string start = ExportTools.Number(cut.In - ExportPlanner.TimeTolerance);
        string end = ExportTools.Number(cut.Out - ExportPlanner.TimeTolerance);
        string shift = ExportTools.Number(cut.In);
        // Cut by presentation time. Output seeking and duration flags can omit reordered video packets.
        args.AddRange([$"-bsf:{stream.Track}",
            $"noise=amount=0:drop='lt(pts*tb,{start})+gte(pts*tb,{end})',setts=pts=PTS-{shift}/TB:dts=DTS-{shift}/TB"]);
    }

    private static void ConfigureEncoder(List<string> args, StreamPlan stream, VideoSettings video, ExportSettings settings,
        SourceCut cut, bool filterTrim, string[] tempo)
    {
        int track = stream.Track;
        if (stream.Kind == "audio")
        {
            var filters = new List<string>();
            if (filterTrim)
                filters.Add($"atrim=start={ExportTools.Number(cut.In)}:end={ExportTools.Number(cut.Out)},asetpts=PTS-{ExportTools.Number(cut.In)}/TB");
            if (cut.Speed != 1)
            {
                filters.AddRange(tempo);
                filters.Add($"atrim=duration={ExportTools.Number(cut.Length)}");
            }
            if (ExportPlanner.ChannelFilter(cut.Source.Tracks[track], stream) is { } channelFilter) filters.Add(channelFilter);
            if (Math.Abs(settings.AudioVolume - 1.0) > 0.001)
                filters.Add(settings.AudioVolume <= 0.001 ? "volume=0" : $"volume={ExportTools.Number(Math.Clamp(settings.AudioVolume, 0.0, 1.0))}");
            if (filters.Count > 0) args.AddRange([$"-filter:{track}", string.Join(',', filters)]);
            args.AddRange([$"-c:{track}", stream.Codec, $"-ac:{track}", $"{stream.Channels}", $"-ar:{track}", $"{stream.SampleRate}"]);
            if (stream.Codec == "flac")
                args.AddRange([$"-sample_fmt:{track}", "s32", $"-bits_per_raw_sample:{track}", "24"]);
            else args.AddRange([$"-b:{track}", $"{ExportPlanner.AudioBitrate(stream.Channels)}k"]);
            if (stream.Layout.Length > 0) args.AddRange([$"-channel_layout:{track}", stream.Layout]);
            return;
        }

        int crf = video.Codec == "vp9"
            ? video.Quality switch { 0 => 37, 2 => 23, _ => 30 }
            : video.Quality switch { 0 => 28, 2 => 18, _ => 23 };
        string trim = !filterTrim ? "" : $"trim=start={ExportTools.Number(cut.In)}:end={ExportTools.Number(cut.Out)},";
        if (filterTrim)
            trim += cut.Speed == 1 ? $"setpts=PTS-{ExportTools.Number(cut.In)}/TB,"
                : $"settb=AVTB,setpts=(PTS-{ExportTools.Number(cut.In)}/TB)/{ExportTools.Number(cut.Speed)},";
        string fps = video.Variable ? "" : $"fps={video.Rate},";
        string effects = cut.VideoFilter;
        if (effects.Length > 0) effects += ",";
        string pixelPadding = cut.Crop?.IsEdited == true
            ? "pad=ceil(iw/2)*2:ceil(ih/2)*2:0:0," : "";
        args.AddRange([$"-c:{track}", video.Encoder, $"-threads:{track}", "4",
            $"-filter:{track}", $"{trim}{effects}{fps}{pixelPadding}scale={video.Width}:{video.Height}:force_original_aspect_ratio=decrease:force_divisible_by=2:reset_sar=1,pad={video.Width}:{video.Height}:(ow-iw)/2:(oh-ih)/2",
            $"-pix_fmt:{track}", "yuv420p"]);
        if (video.TargetBitrate > 0) args.AddRange([$"-b:{track}", $"{video.TargetBitrate}"]);
        else args.AddRange([$"-crf:{track}", $"{crf}"]);
        if (video.Variable) args.AddRange([$"-fps_mode:{track}", "passthrough", $"-enc_time_base:{track}", "1:120000",
            $"-bf:{track}", "0", $"-x264-params:{track}", "repeat-headers=1"]);
        if (video.Codec == "vp9")
        {
            if (video.TargetBitrate == 0) args.AddRange([$"-b:{track}", "0"]);
            args.AddRange([$"-deadline:{track}", "good", $"-cpu-used:{track}", "4"]);
        }
        else args.AddRange([$"-preset:{track}", "fast"]);
    }

    private static async Task VerifyRetainedPacketsAsync(SourceCut cut, StreamPlan[] streams, string output, CancellationToken token)
    {
        Packet[] actual = await ExportTools.ProbePacketsAsync(output, token).ConfigureAwait(false);
        foreach (var stream in streams.Where(s => s.Copy))
        {
            var expected = cut.Retained(cut.Source.Tracks[stream.Track].Index).ToArray();
            var written = actual.Where(p => p.Track == stream.Track).ToArray();
            if (expected.Length != written.Length || expected.Where((packet, index) => packet.Hash != written[index].Hash ||
                Math.Abs(packet.Time - cut.Source.Start - cut.In - written[index].Time) > .0015).Any())
                throw new IOException($"Track {stream.Track + 1} ({stream.Kind}) could not copy the exact retained packets. No output was saved.");
        }
    }
}
