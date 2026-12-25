using System.Globalization;
using System.IO;

namespace REViceEditor.Export;

internal sealed record ExportSettings(string Container, bool Custom, int Height = 0, string? Rate = null,
    int Quality = 1, string? Codec = null, bool KeepCompatibleVideo = false,
    double AudioVolume = 1.0, string AudioChannelMode = "Same as source");
internal sealed record VideoSettings(string Codec, string Encoder, int Width, int Height, string Rate, int Quality,
    bool Variable, int TargetBitrate);
internal sealed record StreamPlan(int Track, string Kind, string InputCodec, bool Copy, string Reason, int Channels,
    int SampleRate, string Layout, string Codec, string Language, string Title);
internal sealed record ExportPlan(SourceCut[] Cuts, ExportSettings Settings, VideoSettings Video, StreamPlan[] Streams,
    string? Blocked, string Suggestion, string Size, ExportChapter[] Chapters, string ReviewNotice)
{
    public double Duration => Cuts.Sum(cut => cut.Length);
    public bool Converts => Streams.Any(stream => !stream.Copy);
    public bool NeedsApproval => Converts || ReviewNotice.Length > 0;
}

internal static class ExportPlanner
{
    internal const double TimeTolerance = .00051;
    internal static readonly string[] SupportedContainers = ["mp4", "mov", "mkv"];

    internal static string? NormalizeContainer(string? extensionOrName)
    {
        if (string.IsNullOrWhiteSpace(extensionOrName)) return null;
        return extensionOrName.Trim().TrimStart('.').ToLowerInvariant() switch
        {
            "mp4" or "m4v" => "mp4",
            "mov" or "qt" => "mov",
            "mkv" or "mka" or "mks" => "mkv",
            _ => null
        };
    }

    internal static string? SourceContainer(SourceCut cut) => NormalizeContainer(Path.GetExtension(cut.Source.Path));

    /// <summary>
    /// Chooses the output container automatically:
    /// - Single clip or all clips sharing one supported container: retain that container whenever it supports the planned output.
    /// - Mixed containers (or fallback when shared container is blocked): select the container that preserves the most original
    ///   streams, channel layouts, and compatible metadata with the fewest conversions.
    /// </summary>
    internal static string ChooseContainer(SourceCut[] cuts, bool custom, int height, string? rate, int quality,
        string? codec, bool keepCompatibleVideo, double audioVolume, string audioChannelMode, string encoders)
    {
        ExportPlan Build(string container) => Create(cuts, new ExportSettings(
            container, custom, height, rate, quality, codec, keepCompatibleVideo, audioVolume, audioChannelMode), encoders);

        var sourceContainers = cuts.Select(SourceContainer).ToArray();
        var distinct = sourceContainers.Where(c => c != null).Cast<string>().Distinct().ToArray();

        // Single clip or shared container: prefer it whenever it supports the planned output.
        if (distinct.Length == 1 && sourceContainers.All(c => c == distinct[0]))
        {
            var shared = distinct[0];
            if (Build(shared).Blocked == null) return shared;
        }

        // Mixed containers (or fallback): score candidates by preservation & fewest conversions.
        var durationByContainer = cuts
            .Select((cut, i) => (Container: sourceContainers[i], cut.Length))
            .Where(x => x.Container != null)
            .GroupBy(x => x.Container!)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Length));

        var candidates = SupportedContainers.Select(container =>
        {
            var plan = Build(container);
            int copied = plan.Streams.Count(s => s.Copy);
            int conversions = plan.Streams.Count(s => !s.Copy);
            int preservedLayouts = plan.Streams.Count(s => s.Kind == "audio" &&
                (s.Copy || cuts.All(cut => AudioLayout(cut.Source.Tracks[s.Track]) == s.Layout)));
            bool losslessAudioConversion = plan.Streams.Where(s => !s.Copy && s.Kind == "audio").All(s => s.Codec == "flac");
            bool rotationPreserved = !plan.Streams.Any(s => s.Reason.Contains("rotation", StringComparison.OrdinalIgnoreCase));
            int chaptersKept = plan.Chapters.Length;
            bool inInputs = durationByContainer.ContainsKey(container);
            double inputDuration = durationByContainer.GetValueOrDefault(container);
            int tiePriority = container switch { "mkv" => 3, "mp4" => 2, _ => 1 };
            return (Container: container,
                Unblocked: plan.Blocked == null ? 1 : 0,
                Copied: copied,
                PreservedLayouts: preservedLayouts,
                ChaptersKept: chaptersKept,
                RotationPreserved: rotationPreserved ? 1 : 0,
                FewestConversions: -conversions,
                LosslessAudio: losslessAudioConversion ? 1 : 0,
                InInputs: inInputs ? 1 : 0,
                InputDuration: inputDuration,
                TiePriority: tiePriority);
        });

        return candidates
            .OrderByDescending(c => c.Unblocked)
            .ThenByDescending(c => c.Copied)
            .ThenByDescending(c => c.PreservedLayouts)
            .ThenByDescending(c => c.ChaptersKept)
            .ThenByDescending(c => c.RotationPreserved)
            .ThenByDescending(c => c.FewestConversions)
            .ThenByDescending(c => c.LosslessAudio)
            .ThenByDescending(c => c.InInputs)
            .ThenByDescending(c => c.InputDuration)
            .ThenByDescending(c => c.TiePriority)
            .First().Container;
    }

    internal static ExportPlan Create(SourceCut[] cuts, ExportSettings settings, string encoders)
    {
        int count = cuts[0].Source.Tracks.Length;
        string? blocked = null;
        bool joinable = cuts.All(c => c.Source.Tracks.Select(t => t.Kind)
            .SequenceEqual(cuts[0].Source.Tracks.Select(t => t.Kind)));
        if (!joinable)
            blocked = "The clips have different track layouts. This sequence cannot be joined without adding or removing tracks.";
        var notices = new List<string>();
        var chapters = RemapChapters(cuts, settings.Container, notices);
        bool speedChanged = cuts.Any(cut => cut.Speed != 1);

        var videos = cuts.Select(cut => (cut.Length, Track: cut.Source.Tracks.First(t => t.Kind == "video"), cut.Crop)).ToArray();
        var dimensions = videos.GroupBy(x => CropGeometry.Canvas(x.Track, x.Crop))
            .Select(group => (group.Key, Seconds: group.Sum(x => x.Length))).ToArray();
        var size = dimensions.OrderByDescending(x => (long)x.Key.Width * x.Key.Height)
            .ThenByDescending(x => x.Seconds).First().Key;
        var rates = videos.GroupBy(x => x.Track.Rate).Select(group => (Rate: group.Key, Seconds: group.Sum(x => x.Length)))
            .Where(x => ExportTools.Rate(x.Rate) > 0).OrderByDescending(x => x.Seconds)
            .ThenBy(x => ExportTools.Rate(x.Rate)).ToArray();
        string rate = settings.Rate ?? (rates.Length > 0 ? rates[0].Rate : "30");
        int height = settings.Height == 0 ? size.Height : settings.Height;
        int width = size.Height > 0 ? (int)Math.Round(size.Width * (double)height / size.Height / 2) * 2 : 0;
        height -= height % 2;

        string common = videos.Select(x => x.Track.Codec).Distinct().Count() == 1 ? videos[0].Track.Codec : "h264";
        string codec = settings.Codec ?? (CanEncode(common, settings.Container, encoders) ? common : "h264");
        string encoder = Encoder(codec);
        bool variable = !settings.Custom && settings.Container == "mkv" && codec == "h264";
        // Source average bitrate assumes source cadence. Use the existing quality preset for retimed video.
        int target = settings.Custom || speedChanged ? 0 : (int)Math.Clamp(cuts.SelectMany(cut => cut.Source.Tracks
            .Where(track => track.Kind == "video").Select(track => track.Bitrate > 0 ? track.Bitrate : cut.TrackCut(track.Index).Size * 8 / cut.SourceLength)).Max(), 0, int.MaxValue);
        var video = new VideoSettings(codec, encoder, width, height, rate, settings.Custom ? settings.Quality : 2, variable, target);
        var streams = new List<StreamPlan>();
        if (joinable)
        {
            for (int i = 0; i < count; i++)
            {
                var tracks = cuts.Select(cut => cut.Source.Tracks[i]).ToArray();
                var first = tracks[0];
                string reason = "";
                if (tracks.Any(track => !CanMux(track, settings.Container)))
                    reason = $"the {settings.Container.ToUpperInvariant()} container cannot preserve {first.Codec} in this track";
                else if (settings.Container == "mkv" && tracks.Any(track => track.Rotation != 0))
                    reason = "the MKV export path cannot preserve the source rotation metadata";
                else if (tracks.Any(track => track.Signature != first.Signature))
                    reason = "the clips use different stream formats or decoder configuration";
                else if (cuts.Where((cut, index) => !cut.TrackCut(tracks[index].Index).Copy).Any())
                    reason = "an exact trim needs an independent start packet and an exact end boundary";
                else if (settings.Custom && !settings.KeepCompatibleVideo && first.Kind == "video")
                    reason = "Custom video settings were selected";
                if (first.Kind == "video" && cuts.Any(cut => cut.AdjustFilter.Length > 0))
                    reason = reason.Length == 0 ? "Adjust settings are applied to retained footage"
                        : reason + ", and Adjust settings are applied to retained footage";
                if (first.Kind == "video" && cuts.Any(cut => FilterLooks.IsApplied(cut.Look, cut.LookIntensity)))
                    reason = reason.Length == 0 ? "a Filters look is applied to retained footage"
                        : reason + ", and a Filters look is applied to retained footage";
                if (first.Kind == "video" && cuts.Any(cut => cut.Crop?.IsEdited == true))
                    reason = reason.Length == 0 ? "Crop geometry is applied to retained footage"
                        : reason + ", and Crop geometry is applied to retained footage";
                if (speedChanged && first.Kind is ("video" or "audio"))
                {
                    string speedReason = first.Kind == "audio" ? "clip speed changes require pitch-preserving audio retiming"
                        : "clip speed changes require retiming video";
                    reason = reason.Length == 0 ? speedReason : $"{reason}, and {speedReason}";
                }

                var languages = tracks.Select(track => track.Language).Where(value => value.Length > 0).Distinct().ToArray();
                var titles = tracks.Select(track => track.Title).Where(value => value.Length > 0).Distinct().ToArray();
                if (languages.Length > 1 || titles.Length > 1 || tracks.Any(track => track.Tags != first.Tags))
                    notices.Add($"Track {i + 1} has conflicting labels or dispositions. The output uses the first specified language and title and the first clip's dispositions.");
                if ((cuts.Length > 1 || !cuts[0].Whole || speedChanged) && first.Kind is not ("video" or "audio"))
                    blocked ??= $"Track {i + 1} ({first.Kind}) requires timestamp remapping for this edit. This path cannot preserve it.";
                if (reason.Length > 0 && first.Kind is not ("video" or "audio"))
                    blocked ??= $"Track {i + 1} ({first.Kind}) cannot be preserved because {reason}.";
                if (reason.Length > 0 && first.Kind == "video")
                {
                    if (width < 2 || height < 2 || !CanEncode(codec, settings.Container, encoders))
                        blocked ??= $"The proposed {codec} encoder or output dimensions are unavailable.";
                    if (tracks.Any(track => track.Transfer is "smpte2084" or "arib-std-b67"))
                        blocked ??= $"Video track {i + 1} requires HDR encoding or tone mapping that this path has not verified.";
                    if (tracks.Any(track => track.Rotation != 0))
                        reason += ", and rotation will be baked into the video";
                    reason += ", using 8-bit SDR output. Source color and orientation metadata may change";
                }
                var widest = tracks.MaxBy(track => track.Channels)!;
                string? requestedMode = first.Kind == "audio" ? settings.AudioChannelMode switch
                {
                    "Stereo" => "stereo",
                    "Mono" => "mono",
                    _ => null
                } : null;
                bool volumeChanged = first.Kind == "audio" && Math.Abs(settings.AudioVolume - 1.0) > 0.001;
                if (first.Kind == "audio" && (requestedMode != null || volumeChanged))
                {
                    var audioReasons = new List<string>();
                    if (reason.Length > 0) audioReasons.Add(reason);
                    if (requestedMode != null)
                        audioReasons.Add($"converting audio channels to {(requestedMode == "mono" ? "Mono" : "Stereo")}");
                    if (volumeChanged)
                        audioReasons.Add(settings.AudioVolume <= 0.001
                            ? "muting audio"
                            : $"setting audio volume to {Math.Round(settings.AudioVolume * 100):0}%");
                    reason = string.Join("; ", audioReasons);
                }

                int channels = requestedMode == "mono" ? 1 : requestedMode == "stereo" ? 2 : widest.Channels;
                string layout = requestedMode ?? AudioLayout(widest);
                int sampleRate = tracks.Max(track => track.SampleRate);
                string outputCodec = reason.Length == 0 ? first.Codec : first.Kind == "video" ? codec :
                    !settings.Custom && settings.Container == "mkv" ? "flac" : "aac";
                if (reason.Length > 0 && first.Kind == "audio")
                {
                    if (!encoders.Contains($" {outputCodec} ", StringComparison.Ordinal))
                        blocked ??= $"The {outputCodec} encoder is unavailable.";
                    if (tracks.Any(track => AudioLayout(track) != layout))
                    {
                        if (requestedMode == null)
                        {
                            if (!Speakers.TryGetValue(layout, out var outputSpeakers) || tracks.Any(track =>
                                !Speakers.TryGetValue(AudioLayout(track), out var speakers) || speakers.Except(outputSpeakers).Any()))
                                blocked ??= $"Track {i + 1} has channel layouts without a verified lossless speaker mapping.";
                            else
                                reason += $", mapping speakers to {layout} with unused channels silent";
                        }
                        else
                        {
                            string fromLayouts = string.Join("/", tracks.Select(track => AudioLayout(track) is { Length: > 0 } l ? l : $"{track.Channels}ch").Distinct());
                            reason += $", converting from {fromLayouts} to {layout}";
                        }
                    }
                    if (tracks.Any(track => track.SampleRate != sampleRate)) reason += $", resampling to {sampleRate} Hz";
                    if (tracks.Any(track => track.Codec == "truehd")) reason += ", without TrueHD/Atmos metadata";
                }
                streams.Add(new StreamPlan(i, first.Kind, string.Join("/", tracks.Select(t => t.Codec).Distinct()),
                    reason.Length == 0, reason, channels, sampleRate, layout, outputCodec,
                    languages.FirstOrDefault() ?? "", titles.FirstOrDefault() ?? ""));
            }
        }

        string quality = target > 0 ? $"target {target / 1_000_000.0:F2} Mb/s" :
            video.Quality switch { 0 => "smaller", 2 => "higher quality", _ => "balanced quality" };
        string timing = video.Variable ? speedChanged ? "retimed cadence (variable frame timing)"
            : "original cadence (variable frame timing)" : $"{RateLabel(rate)} fps fixed";
        string suggestion = streams.Any(s => s.Kind == "video" && !s.Copy)
            ? $"{codec.ToUpperInvariant()}, {width} × {height}, {timing}, {quality}."
            : "Copy compatible video with original frame timing.";
        string estimate = blocked == null ? Estimate(cuts, streams, video) : "Unavailable";
        return new ExportPlan(cuts, settings, video, [.. streams], blocked, suggestion, estimate, chapters, string.Join("\n", notices));
    }

    private static ExportChapter[] RemapChapters(SourceCut[] cuts, string container, List<string> notices)
    {
        var chapters = new List<ExportChapter>();
        int invalid = 0;
        double offset = 0;
        foreach (var cut in cuts)
        {
            foreach (var chapter in cut.Source.Chapters)
            {
                if (!double.IsFinite(chapter.Start) || !double.IsFinite(chapter.End) || chapter.End <= chapter.Start)
                {
                    invalid++;
                    continue;
                }
                double start = Math.Max(chapter.Start - cut.Source.Start, cut.In);
                double end = Math.Min(chapter.End - cut.Source.Start, cut.Out);
                if (end > start) chapters.Add(new ExportChapter(offset + (start - cut.In) / cut.Speed,
                    offset + (end - cut.In) / cut.Speed, chapter.Title));
            }
            offset += cut.Length;
        }
        if (invalid > 0) notices.Add($"{invalid} source chapter(s) have invalid timestamps and would be omitted.");
        if (container == "mkv" || chapters.Count == 0) return [.. chapters.OrderBy(chapter => chapter.Start)];
        notices.Add($"The {container.ToUpperInvariant()} export path cannot preserve exact chapter intervals. {chapters.Count} retained chapter(s) would be omitted. Choose MKV to keep them.");
        return [];
    }

    private static readonly Dictionary<string, string[]> Speakers = new()
    {
        ["mono"] = ["FC"], ["stereo"] = ["FL", "FR"], ["2.1"] = ["FL", "FR", "LFE"],
        ["3.0"] = ["FL", "FR", "FC"], ["quad"] = ["FL", "FR", "BL", "BR"],
        ["5.0"] = ["FL", "FR", "FC", "BL", "BR"], ["5.0(side)"] = ["FL", "FR", "FC", "SL", "SR"],
        ["5.1"] = ["FL", "FR", "FC", "LFE", "BL", "BR"], ["5.1(side)"] = ["FL", "FR", "FC", "LFE", "SL", "SR"],
        ["7.1"] = ["FL", "FR", "FC", "LFE", "BL", "BR", "SL", "SR"],
        ["7.1(wide)"] = ["FL", "FR", "FC", "LFE", "BL", "BR", "FLC", "FRC"],
        ["7.1(wide-side)"] = ["FL", "FR", "FC", "LFE", "FLC", "FRC", "SL", "SR"],
        ["octagonal"] = ["FL", "FR", "FC", "BL", "BR", "BC", "SL", "SR"]
    };

    private static string AudioLayout(TrackInfo track) => track.Layout.Length > 0 ? track.Layout : track.Channels switch
    {
        1 => "mono", 2 => "stereo", 6 => "5.1", 8 => "7.1", _ => ""
    };

    internal static string? ChannelFilter(TrackInfo input, StreamPlan stream)
    {
        string layout = AudioLayout(input);
        if (layout == stream.Layout) return null;
        if (Speakers.TryGetValue(stream.Layout, out var targetSpeakers) &&
            Speakers.TryGetValue(layout, out var sourceSpeakers) &&
            !sourceSpeakers.Except(targetSpeakers).Any())
        {
            return $"pan={stream.Layout}|" + string.Join('|', sourceSpeakers.Select(speaker => $"{speaker}={speaker}"));
        }
        // Downmix/upmix (e.g., 7.1/5.1 -> stereo or stereo -> mono): let FFmpeg apply standard -ac / -channel_layout conversion.
        return null;
    }

    internal static string AudioDescription(StreamPlan stream) => stream.Codec == "flac" ? "24-bit lossless" : $"{AudioBitrate(stream.Channels)} kb/s";

    internal static string RateLabel(string rate) => ExportTools.Rate(rate).ToString("0.###", CultureInfo.InvariantCulture);
    internal static int AudioBitrate(int channels) => Math.Clamp(96 * channels, 96, 512);
    private static string Encoder(string codec) => codec switch { "hevc" => "libx265", "vp9" => "libvpx-vp9", _ => "libx264" };
    private static bool CanEncode(string codec, string container, string available) =>
        (codec is "h264" or "hevc" || codec == "vp9" && container == "mkv") &&
        available.Contains($" {Encoder(codec)} ", StringComparison.Ordinal);

    private static bool CanMux(TrackInfo track, string container) => (container, track.Kind) switch
    {
        ("mkv", "video") => track.Codec is "h264" or "hevc" or "vp8" or "vp9" or "av1" or "mpeg4" or "mpeg2video" or "ffv1" or "mjpeg" or "prores",
        ("mkv", "audio") => track.Codec is "aac" or "truehd" or "ac3" or "eac3" or "dts" or "opus" or "flac" or "vorbis" or "mp3" or "alac" || track.Codec.StartsWith("pcm_", StringComparison.Ordinal),
        ("mkv", "subtitle") => track.Codec is "subrip" or "ass" or "ssa" or "hdmv_pgs_subtitle" or "dvd_subtitle" or "webvtt",
        ("mkv", "attachment") => track.Codec is "ttf" or "otf" or "mjpeg" or "png" or "",
        ("mp4" or "mov", "video") => track.Codec is "h264" or "hevc" or "mpeg4" or "av1" || container == "mov" && track.Codec is ("prores" or "mjpeg"),
        ("mp4" or "mov", "audio") => track.Codec is "aac" or "ac3" or "eac3" or "alac" or "mp3" ||
            container == "mov" && track.Codec.StartsWith("pcm_", StringComparison.Ordinal),
        ("mp4" or "mov", "subtitle") => track.Codec == "mov_text",
        _ => false
    };

    private static string Estimate(SourceCut[] cuts, List<StreamPlan> streams, VideoSettings video)
    {
        double low = 0, high = 0;
        foreach (var cut in cuts)
        {
            if (cut.Whole && streams.All(s => s.Copy))
            {
                low += cut.Source.Bytes;
                high += cut.Source.Bytes;
                continue;
            }
            foreach (var stream in streams)
            {
                var track = cut.Source.Tracks[stream.Track];
                if (stream.Copy)
                {
                    double bytes = cut.Packets != null ? cut.TrackCut(track.Index).Size : track.Bitrate * cut.Length / 8;
                    if (bytes <= 0) return "Unavailable (source track bitrate unknown)";
                    low += bytes;
                    high += bytes;
                }
                else if (stream.Kind == "audio")
                {
                    if (stream.Codec == "flac")
                    {
                        double pcmBytes = 3.0 * stream.Channels * stream.SampleRate * cut.Length;
                        low += pcmBytes * .25;
                        high += pcmBytes;
                    }
                    else
                    {
                        double aacBytes = AudioBitrate(stream.Channels) * 1000 * cut.Length / 8;
                        low += aacBytes;
                        high += aacBytes;
                    }
                }
                else if (video.TargetBitrate > 0)
                {
                    low += video.TargetBitrate * cut.Length / 8;
                    high += video.TargetBitrate * cut.Length / 8;
                }
                else
                {
                    double cadence = video.Variable && cut.Speed != 1 && track.FramesPerSecond > 0
                        ? track.FramesPerSecond * cut.Speed : ExportTools.Rate(video.Rate);
                    double samples = (double)video.Width * video.Height * cadence * cut.Length / 8;
                    double codecFactor = video.Codec == "h264" ? 1 : .75;
                    var range = video.Quality switch { 0 => (.04, .10), 2 => (.10, .28), _ => (.06, .19) };
                    low += samples * range.Item1 * codecFactor;
                    high += samples * range.Item2 * codecFactor;
                }
            }
        }
        static double MiB(double bytes) => (bytes * 1.01 + 4096) / (1024 * 1024);
        return high > low ? $"{MiB(low):F2}–{MiB(high):F2} MiB" : $"About {MiB(low):F2} MiB";
    }
}
