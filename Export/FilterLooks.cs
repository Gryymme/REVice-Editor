namespace REViceEditor.Export;

/// <summary>SDR looks in the normalized YUV working format shared by Adjust and export.</summary>
internal static class FilterLooks
{
    internal const string Original = "ORIGINAL";

    // Luma is offset + gain*x + contrast*x(1-x)(2x-1) + mids*x(1-x).
    internal sealed record Look(string Name, double Offset, double Gain, double Contrast, double Mids,
        double Saturation, int Blue, int Red);

    private static readonly Look[] Presets =
    [
        new("VIVID",            0,     1,    .38,  .12, 1.30,   0,  0),
        new("VIVID WARM",       0,     1,    .38,  .12, 1.28, -10,  6),
        new("VIVID COOL",       0,     1,    .38,  .12, 1.28,  11, -5),
        new("DRAMATIC",       .05,   .88,   1.32, -.18,  .82,   0,  0),
        new("DRAMATIC WARM",  .05,   .88,   1.32, -.18,  .85, -12,  7),
        new("DRAMATIC COOL",  .05,   .88,   1.32, -.18,  .85,  13, -6),
        new("MONO",         .046,  .908,      0,  .07,    0,   0,  0),
        new("SILVERTONE",    .015,   .97,    .84, -.11,    0,   0,  0),
        new("NOIR",     -.075/.85, 1/.85,   1.18,    0,    0,   0,  0)
    ];

    internal static IReadOnlyList<string> Names { get; } = [Original, .. Presets.Select(look => look.Name)];

    internal static Look? Find(string name) => Presets.FirstOrDefault(look => look.Name == name);

    internal static double Strength(double intensity) => double.IsFinite(intensity) ? Math.Clamp(intensity / 100, 0, 1) : 0;

    internal static bool IsApplied(string name, double intensity) => Strength(intensity) > 0 && Find(name) != null;

    internal static string Combine(string adjustments, string name, double intensity)
    {
        string look = Build(name, intensity);
        if (look.Length == 0) return adjustments;
        return (adjustments.Length == 0 ? AdjustmentFilters.WorkingFormat : adjustments) + "," + look;
    }

    internal static string Build(string name, double intensity)
    {
        var look = Find(name);
        double strength = Strength(intensity);
        if (look == null || strength == 0) return "";
        string mix = ExportTools.Number(strength);
        string luma = $"({ExportTools.Number(look.Offset)})+{ExportTools.Number(look.Gain)}*ld(0)" +
            $"+{ExportTools.Number(look.Contrast)}*ld(2)+({ExportTools.Number(look.Mids)})*ld(1)";
        string Chroma(int offset) =>
            $"round(val+{mix}*(clip(128+(val-128)*{ExportTools.Number(look.Saturation)}+({ExportTools.Number(offset)}),16,240)-val))";
        return "lutyuv=y='st(0,clip((val-16)/219,0,1));st(1,ld(0)*(1-ld(0)));st(2,ld(1)*(2*ld(0)-1));" +
            $"round(val+{mix}*(16+219*clip({luma},0,1)-val))':u='{Chroma(look.Blue)}':v='{Chroma(look.Red)}'";
    }
}
