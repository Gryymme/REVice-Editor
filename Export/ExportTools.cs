using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace REViceEditor.Export;

internal sealed record TrackInfo(int Index, string Kind, string Codec, string Signature, string Tags,
    int Width, int Height, string Rate, int SampleRate, int Channels, string Layout, double Bitrate,
    string PixelFormat, string Transfer, double Rotation, string Language, string Title, string SampleAspectRatio = "1:1")
{
    public double FramesPerSecond => ExportTools.Rate(Rate);
    public bool IsDefault { get; init; }
}

internal readonly record struct Packet(int Track, double Time, long Size, bool Key, string Hash);
internal sealed record ExportChapter(double Start, double End, string Title);
internal sealed record SourceInfo(string Path, double Duration, double Start, long Bytes, long LastWriteTicks, TrackInfo[] Tracks, ExportChapter[] Chapters);
internal sealed record SourceCut(SourceInfo Source, double In, double Out, bool Whole, Packet[]? Packets, string AdjustFilter = "",
    string Look = FilterLooks.Original, double LookIntensity = 100, CropState? Crop = null, double Speed = 1)
{
    internal string VideoFilter => FilterLooks.Combine(CropGeometry.Compose(AdjustFilter, Crop), Look, LookIntensity);
    public double SourceLength => Out - In;
    public double Length => SourceLength / Speed;
    private Dictionary<int, (bool Copy, long Size)>? _trackCuts;
    public IEnumerable<Packet> Retained(int track) => (Packets ?? []).Where(p => p.Track == track &&
        p.Time - Source.Start >= In - ExportPlanner.TimeTolerance &&
        p.Time - Source.Start < Out - ExportPlanner.TimeTolerance);

    public (bool Copy, long Size) TrackCut(int track)
    {
        if (_trackCuts == null) Prepare();
        return _trackCuts!.GetValueOrDefault(track);
    }

    public void Prepare()
    {
        var cuts = new Dictionary<int, (bool Copy, long Size)>();
        foreach (var track in Source.Tracks)
        {
            long size = 0;
            double first = double.PositiveInfinity;
            bool firstKey = false;
            bool endsAtBoundary = Out >= Source.Duration - ExportPlanner.TimeTolerance;
            foreach (var packet in Packets ?? [])
            {
                if (packet.Track != track.Index) continue;
                double time = packet.Time - Source.Start;
                if ((track.Kind != "video" || packet.Key) && Math.Abs(time - Out) <= ExportPlanner.TimeTolerance)
                    endsAtBoundary = true;
                if (time < In - ExportPlanner.TimeTolerance || time >= Out - ExportPlanner.TimeTolerance) continue;
                if (double.IsPositiveInfinity(first)) firstKey = packet.Key;
                first = Math.Min(first, time);
                size += packet.Size;
            }
            bool startsAtBoundary = In <= ExportPlanner.TimeTolerance ||
                Math.Abs(first - In) <= ExportPlanner.TimeTolerance && (track.Kind != "video" && track.Codec != "truehd" || firstKey);
            cuts.Add(track.Index, (Whole || size > 0 && startsAtBoundary && endsAtBoundary, size));
        }
        _trackCuts = cuts;
    }
}

internal static class ExportTools
{
    private static string Tool(string name) => Path.Combine(AppContext.BaseDirectory, name + ".exe");
    internal static bool FfmpegAvailable => File.Exists(Tool("ffmpeg"));
    internal static bool FfprobeAvailable => File.Exists(Tool("ffprobe"));
    internal static bool Available => FfmpegAvailable && FfprobeAvailable;
    private static bool? _hasRubberBand;
    internal static string Number(double value) => value.ToString("0.#########", CultureInfo.InvariantCulture);

    internal static IEnumerable<string> TempoFilters(double speed)
    {
        if (speed == 1) return [];
        int stages = (int)Math.Ceiling(Math.Abs(Math.Log2(speed)));
        double factor = Math.Clamp(Math.Pow(speed, 1.0 / stages), .5, 2);
        return Enumerable.Repeat($"atempo={Number(factor)}", stages);
    }

    internal static async Task<string[]> AudioTempoFiltersAsync(double speed, bool flushTail, CancellationToken token)
    {
        if (speed is < .5 or > 2)
        {
            _hasRubberBand ??= (await RunAsync("ffmpeg", ["-hide_banner", "-filters"], token)
                .ConfigureAwait(false)).Contains(" rubberband ", StringComparison.Ordinal);
            if (_hasRubberBand == true)
            {
                string tempo = $"rubberband=tempo={Number(speed)}:window=short:transients=smooth:channels=together";
                return flushTail ? [$"apad=pad_dur={Number(Math.Max(.1, .025 * speed))}", tempo] : [tempo];
            }
        }
        return [.. TempoFilters(speed)];
    }
    private static double Parse(string? value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ? result : 0;
    private static double ReadChapterTime(JsonElement chapter, string name) =>
        double.TryParse(Read(chapter, name), NumberStyles.Float, CultureInfo.InvariantCulture, out double result) ? result : double.NaN;
    internal static double Rate(string value)
    {
        string[] pieces = value.Split('/');
        double denominator = pieces.Length == 2 ? Parse(pieces[1]) : 1;
        return denominator > 0 ? Parse(pieces[0]) / denominator : 0;
    }

    internal static Task<string> RunAsync(string tool, IEnumerable<string> args, CancellationToken token,
        Action<double>? progress = null, Action<string>? readLine = null) => RunOutputAsync(tool, args, token, async reader =>
        {
            if (progress == null && readLine == null) return await reader.ReadToEndAsync().ConfigureAwait(false);
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                readLine?.Invoke(line);
                if (progress != null && line.StartsWith("out_time_us=", StringComparison.Ordinal))
                    progress(Parse(line[12..]) / 1_000_000);
            }
            return "";
        });

    private const string PreviewScale = "scale=960:540:force_original_aspect_ratio=decrease:reset_sar=1";
    private const string CachedFrameFormat = "setparams=range=limited,format=yuv444p";
    internal const int FilterTileSize = 96;

    internal static Task<byte[]> RenderAdjustedFrameAsync(string path, double seconds, string filter, CancellationToken token) =>
        RunOutputAsync("ffmpeg", ["-nostdin", "-v", "error", "-filter_threads", "2", "-threads", "2", "-protocol_whitelist", "file",
            "-ss", Number(seconds), "-i", path, "-map", "0:V:0", "-an", "-sn", "-dn", "-frames:v", "1",
            "-vf", (filter.Length == 0 ? "" : filter + ",") + PreviewScale,
            "-c:v", "png", "-compression_level", "1", "-pix_fmt", "rgb24", "-threads:v", "1",
            "-f", "image2pipe", "pipe:1"], token, ReadBytesAsync);

    // v308 stores uncompressed YUV 4:4:4. The MOV wrapper carries dimensions, SAR and color tags.
    internal static Task<byte[]> DecodeAdjustmentSourceFrameAsync(string path, double seconds, CancellationToken token) =>
        RunOutputAsync("ffmpeg", ["-nostdin", "-v", "error", "-filter_threads", "2", "-threads", "2", "-protocol_whitelist", "file",
            "-ss", Number(seconds), "-i", path, "-map", "0:V:0", "-an", "-sn", "-dn", "-frames:v", "1",
            "-vf", AdjustmentFilters.WorkingFormat, "-c:v", "v308", "-threads:v", "1",
            "-movflags", "+empty_moov+frag_keyframe+default_base_moof+write_colr", "-f", "mov", "pipe:1"], token, ReadBytesAsync);

    internal static Task<byte[]> RenderCachedAdjustedFrameAsync(byte[] sourceFrame, string filter, CancellationToken token)
        => RenderCachedBitmapAsync(sourceFrame, ["-vf", CachedGraph(filter) + "," + PreviewScale], token);

    // The cached frame already went through WorkingFormat. MOV's colr atom does not carry its range.
    private static string CachedGraph(string filter) =>
        CachedFrameFormat + (filter.Length == 0 ? "" : filter[AdjustmentFilters.WorkingFormat.Length..]);

    internal static Task<byte[]> RenderFilterTilesAsync(byte[] sourceFrame, string adjustments, CancellationToken token)
    {
        // Crop in display aspect ratio, then share the small square across the pointwise looks.
        string square = $"crop=w='min(iw,ih/sar)':h='min(ih,iw*sar)',scale={FilterTileSize}:{FilterTileSize},setsar=1";
        return RenderCachedBitmapAsync(sourceFrame, FilterTileGraph(CachedGraph(adjustments) + "," + square), token);
    }

    internal static Task<byte[]> RenderCapturedFilterTilesAsync(byte[] square, CancellationToken token) =>
        RenderPipedBitmapAsync(square, ["-f", "image2pipe", "-c:v", "bmp"],
            FilterTileGraph("scale=out_color_matrix=bt709:out_range=limited,format=yuv444p,setparams=colorspace=bt709:range=limited"), token);

    internal static Task<byte[]> RenderCapturedPhotoAsync(byte[] frame, string graph, CancellationToken token) =>
        RenderPipedBitmapAsync(frame, ["-f", "image2pipe", "-c:v", "bmp"], ["-vf", graph], token);

    internal static Task<byte[]> RenderPhotoPngAsync(byte[] png, string grade, CropState crop, string look,
        double intensity, CancellationToken token)
    {
        const string photoColors = "scale=out_color_matrix=bt709:out_range=limited,format=yuv444p";
        string effects = grade.Length == 0 ? photoColors : grade.Replace(AdjustmentFilters.WorkingFormat, photoColors);
        effects = FilterLooks.Combine(CropGeometry.Compose(effects, crop), look, intensity);
        string alpha = CropGeometry.Compose("format=gray", crop);
        // Run spatial edits on both branches. Color adjustments must never change transparency.
        string graph = $"[0:v]format=rgba,split[color][mask];" +
            $"[color]{effects},scale=in_color_matrix=bt709:in_range=limited:out_range=full,format=rgb24[rgb];" +
            $"[mask]alphaextract,{alpha}[alpha];[rgb][alpha]alphamerge,format=rgba[out]";
        return RunOutputAsync("ffmpeg", ["-nostdin", "-v", "error", "-filter_complex_threads", "2",
            "-f", "image2pipe", "-c:v", "png", "-i", "pipe:0", "-filter_complex", graph,
            "-map", "[out]", "-frames:v", "1", "-c:v", "png", "-threads:v", "1",
            "-f", "image2pipe", "pipe:1"], token, ReadBytesAsync, png);
    }

    internal static Task<byte[]> RenderCapturedAdjustedFrameAsync(byte[] frame, string filter, CancellationToken token)
    {
        const string rgbToWorking = "scale=out_color_matrix=bt709:out_range=limited,format=yuv444p,setparams=colorspace=bt709:range=limited";
        string graph = rgbToWorking + (filter.Length == 0 ? "" : filter[AdjustmentFilters.WorkingFormat.Length..]);
        return RenderPipedBitmapAsync(frame, ["-f", "image2pipe", "-c:v", "bmp"], ["-vf", graph], token);
    }

    private static string[] FilterTileGraph(string sourceGraph)
    {
        int count = FilterLooks.Names.Count;
        var inputs = Enumerable.Range(0, count).Select(index => $"[in{index}]");
        var outputs = Enumerable.Range(0, count).Select(index => $"[tile{index}]");
        string branches = string.Join(';', FilterLooks.Names.Select((name, index) =>
        {
            string look = FilterLooks.Build(name, 100);
            return $"[in{index}]{(look.Length == 0 ? "null" : look)}[tile{index}]";
        }));
        string graph = $"[0:v]{sourceGraph},split={count}{string.Concat(inputs)};" +
            $"{branches};{string.Concat(outputs)}hstack=inputs={count}[tiles]";
        return ["-filter_complex", graph, "-map", "[tiles]"];
    }

    private static Task<byte[]> RenderCachedBitmapAsync(byte[] sourceFrame, string[] graphArgs, CancellationToken token)
        => RenderPipedBitmapAsync(sourceFrame, ["-f", "mov"], graphArgs, token);

    private static Task<byte[]> RenderPipedBitmapAsync(byte[] bytes, string[] inputArgs, string[] graphArgs, CancellationToken token)
        => RunOutputAsync("ffmpeg", ["-nostdin", "-v", "error", "-filter_threads", "2",
            "-filter_complex_threads", "2", "-protocol_whitelist", "pipe", .. inputArgs, "-i", "pipe:0",
            .. graphArgs, "-frames:v", "1",
            "-c:v", "bmp", "-pix_fmt", "bgr24", "-threads:v", "1", "-f", "image2pipe", "pipe:1"], token, ReadBytesAsync, bytes);

    private static async Task<byte[]> ReadBytesAsync(StreamReader reader)
    {
        using var buffer = new MemoryStream();
        await reader.BaseStream.CopyToAsync(buffer).ConfigureAwait(false);
        return buffer.ToArray();
    }

    private static async Task<T> RunOutputAsync<T>(string tool, IEnumerable<string> args, CancellationToken token,
        Func<StreamReader, Task<T>> readOutput, byte[]? input = null)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(Tool(tool))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            RedirectStandardInput = input != null
        };
        foreach (string arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new IOException($"Could not start {tool}.");
        using var cancel = token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        var errors = process.StandardError.ReadToEndAsync();
        var output = readOutput(process.StandardOutput);
        IOException? writeError = null;
        if (input != null)
        {
            using var stdin = process.StandardInput.BaseStream;
            try { await stdin.WriteAsync(input).ConfigureAwait(false); }
            catch (IOException error) { writeError = error; }
        }

        T result = await output.ConfigureAwait(false);
        await process.WaitForExitAsync().ConfigureAwait(false);
        string diagnostic = await errors.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
        {
            string detail = diagnostic.Trim();
            if (detail.Length > 650) detail = detail[^650..];
            throw new IOException($"{tool} exited with code {process.ExitCode}. {detail}");
        }
        if (writeError != null) throw new IOException($"Could not send the frame to {tool}.", writeError);
        return result;
    }

    internal static async Task<SourceInfo> ProbeAsync(string path, CancellationToken token)
    {
        string result = await RunAsync("ffprobe", ["-v", "error", "-protocol_whitelist", "file", "-print_format", "json",
            "-show_format", "-show_streams", "-show_chapters", "-show_data_hash", "sha256", path], token).ConfigureAwait(false);
        using var json = JsonDocument.Parse(result);
        var root = json.RootElement;
        var format = root.GetProperty("format");
        TrackInfo[] tracks = root.GetProperty("streams").EnumerateArray().Select(stream =>
        {
            string[] identity = ["codec_name", "extradata_hash", "profile", "level", "sample_rate", "channels", "channel_layout",
                "width", "height", "pix_fmt", "sample_aspect_ratio", "color_range", "color_space", "color_transfer", "color_primaries", "field_order"];
            var kind = Read(stream, "codec_type");
            string flags = Read(stream, "disposition");
            if (kind == "video" && stream.TryGetProperty("disposition", out var disposition) && Read(disposition, "attached_pic") == "1")
                kind = "attachment";
            string side = Read(stream, "side_data_list");
            double rotation = stream.TryGetProperty("side_data_list", out var sideData)
                ? sideData.EnumerateArray().Sum(item => Parse(Read(item, "rotation"))) : 0;
            string language = stream.TryGetProperty("tags", out var metadata) ? Read(metadata, "language") : "";
            string title = metadata.ValueKind == JsonValueKind.Object ? Read(metadata, "title") : "";
            if (language == "und") language = "";
            string rate = Read(stream, "avg_frame_rate");
            if (Rate(rate) <= 0) rate = Read(stream, "r_frame_rate");
            string tagBitrate = stream.TryGetProperty("tags", out var tagValues)
                ? tagValues.EnumerateObject().FirstOrDefault(p => p.Name.StartsWith("BPS", StringComparison.OrdinalIgnoreCase)).Value.ToString() : "";
            double bitrate = Parse(Read(stream, "bit_rate"));
            return new TrackInfo((int)Parse(Read(stream, "index")), kind, Read(stream, "codec_name"),
                string.Join("|", identity.Select(name => Read(stream, name))) + "|" + side,
                flags, (int)Parse(Read(stream, "width")), (int)Parse(Read(stream, "height")), rate,
                (int)Parse(Read(stream, "sample_rate")), (int)Parse(Read(stream, "channels")), Read(stream, "channel_layout"),
                bitrate > 0 ? bitrate : Parse(tagBitrate), Read(stream, "pix_fmt"), Read(stream, "color_transfer"),
                rotation, language, title, Read(stream, "sample_aspect_ratio"))
            {
                IsDefault = stream.TryGetProperty("disposition", out var trackDisposition) &&
                    Read(trackDisposition, "default") == "1"
            };
        }).ToArray();
        double duration = Parse(Read(format, "duration"));
        if (duration <= 0 || !tracks.Any(track => track.Kind == "video"))
            throw new InvalidDataException("The file has no usable video track or duration.");
        var file = new FileInfo(path);
        var chapters = root.TryGetProperty("chapters", out var chapterList)
            ? chapterList.EnumerateArray().Select(chapter => new ExportChapter(
                ReadChapterTime(chapter, "start_time"), ReadChapterTime(chapter, "end_time"),
                chapter.TryGetProperty("tags", out var tags) ? Read(tags, "title").Replace("\r\n", "\n").Replace('\r', '\n') : "")).ToArray() : [];
        return new SourceInfo(path, duration, Parse(Read(format, "start_time")), file.Length, file.LastWriteTimeUtc.Ticks, tracks, chapters);
    }

    internal static async Task<Packet[]> ProbePacketsAsync(string path, CancellationToken token)
    {
        var packets = new List<Packet>();
        await RunAsync("ffprobe", ["-v", "error", "-protocol_whitelist", "file", "-of", "compact=p=0:nk=0",
            "-show_packets", "-show_entries", "packet=stream_index,pts_time,size,flags,data_hash",
            "-show_data_hash", "sha256", path], token, readLine: line =>
            {
                var columns = line.Split('|', 6);
                if (columns.Length < 5 || !columns[0].StartsWith("stream_index=", StringComparison.Ordinal) ||
                    !columns[1].StartsWith("pts_time=", StringComparison.Ordinal) ||
                    !double.TryParse(columns[1].AsSpan(9), NumberStyles.Float, CultureInfo.InvariantCulture, out double timestamp) ||
                    !columns[2].StartsWith("size=", StringComparison.Ordinal) || !columns[3].StartsWith("flags=", StringComparison.Ordinal) ||
                    !columns[4].StartsWith("data_hash=", StringComparison.Ordinal)) return;
                packets.Add(new Packet((int)Parse(columns[0][13..]), timestamp, (long)Parse(columns[2][5..]),
                    columns[3].Contains('K'), columns[4][10..]));
            }).ConfigureAwait(false);
        return [.. packets];
    }

    internal static async Task<double[]> ProbeVideoFrameTimesAsync(string path, CancellationToken token)
    {
        double? formatStart = null;
        var rawTimes = new List<double>();
        string json = await RunAsync("ffprobe", [
            "-v", "error", "-protocol_whitelist", "file",
            "-select_streams", "V:0",
            "-show_entries", "packet=pts_time,dts_time:format=start_time",
            "-print_format", "json",
            path
        ], token).ConfigureAwait(false);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("format", out var fmt) &&
            double.TryParse(Read(fmt, "start_time"), NumberStyles.Float, CultureInfo.InvariantCulture, out double st) &&
            double.IsFinite(st))
        {
            formatStart = st;
        }

        if (root.TryGetProperty("packets", out var packets))
        {
            foreach (var packet in packets.EnumerateArray())
            {
                if (double.TryParse(Read(packet, "pts_time"), NumberStyles.Float, CultureInfo.InvariantCulture, out double pts) &&
                    double.IsFinite(pts))
                {
                    rawTimes.Add(pts);
                }
                else if (double.TryParse(Read(packet, "dts_time"), NumberStyles.Float, CultureInfo.InvariantCulture, out double dts) &&
                         double.IsFinite(dts))
                {
                    rawTimes.Add(dts);
                }
            }
        }

        if (rawTimes.Count == 0) return [];
        rawTimes.Sort();
        double origin = formatStart ?? rawTimes[0];
        var result = new List<double>(rawTimes.Count);
        double last = double.NegativeInfinity;
        foreach (double raw in rawTimes)
        {
            double normalized = raw - origin;
            if (normalized < -0.001) continue;
            if (normalized < 0) normalized = 0;
            if (normalized - last > 1e-5)
            {
                result.Add(normalized);
                last = normalized;
            }
        }
        return [.. result];
    }

    private static string Read(JsonElement value, string name) =>
        value.TryGetProperty(name, out var property) ? property.ToString() : "";
}
