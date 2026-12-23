namespace REViceEditor.Export;

/// <summary>Builds the same spatial, per-frame filter chain for paused preview and export.</summary>
internal static class AdjustmentFilters
{
    internal const string WorkingFormat = "scale=out_range=limited,format=yuv444p";

    internal static readonly string[] Names =
    [
        "EXPOSURE", "HIGHLIGHTS", "SHADOWS", "CONTRAST", "BRIGHTNESS", "BLACK POINT",
        "SATURATION", "VIBRANCE", "WARMTH", "TINT", "SHARPNESS", "DEFINITION", "NOISE REDUCTION", "VIGNETTE"
    ];

    internal static double Minimum(string name) => name is "SHARPNESS" or "DEFINITION" or "NOISE REDUCTION" ? 0 : -100;

    internal static Dictionary<string, double> NewValues() => Names.ToDictionary(name => name, _ => 0.0);

    internal static string Build(IReadOnlyDictionary<string, double> values, string? liveName = null, double liveValue = 0)
    {
        double Value(string name)
        {
            double value = name == liveName ? liveValue : values.GetValueOrDefault(name);
            return double.IsFinite(value) ? Math.Clamp(value, Minimum(name), 100) / 100 : 0;
        }

        if (Names.All(name => Value(name) == 0)) return "";
        var filters = new List<string> { WorkingFormat };

        // Start in normalized studio luma. Clamp after each operation before feeding the next one.
        const string x = "ld(0)";
        var tone = new List<string> { "st(0,clip((val-16)/219,0,1))" };
        void Tone(string name, Func<double, string> expression)
        {
            double value = Value(name);
            if (value != 0) tone.Add($"st(0,clip({expression(value)},0,1))");
        }
        static string N(double value) => ExportTools.Number(value);

        Tone("EXPOSURE", v => $"{x}*{N(Math.Pow(2, 1.25 * v))}");
        Tone("HIGHLIGHTS", v => $"{x}+({N(.24 * v)})*pow({x},3)");
        Tone("SHADOWS", v => $"{x}+({N(.22 * v)})*pow(1-{x},3)");
        Tone("CONTRAST", v => $".5+({x}-.5)*{N(1 + .65 * v)}");
        Tone("BRIGHTNESS", v => $"{x}+({N(.18 * v)})");
        Tone("BLACK POINT", v => $"({x}-({N(.14 * v)}))/{N(1 - .14 * v)}");
        if (tone.Count > 1) filters.Add($"lutyuv=y='{string.Join(';', tone)};16+219*{x}'");

        void Add(string name, Func<double, string> filter)
        {
            double value = Value(name);
            if (value != 0) filters.Add(filter(value));
        }
        Add("SATURATION", v => $"hue=s={N(1 + .9 * v)}");
        Add("VIBRANCE", v => $"vibrance=intensity={N(.65 * v)}");
        Add("WARMTH", v => $"colorbalance=rs={N(.13 * v)}:rm={N(.18 * v)}:rh={N(.13 * v)}:bs={N(-.13 * v)}:bm={N(-.18 * v)}:bh={N(-.13 * v)}:pl=1");
        Add("TINT", v => $"colorbalance=gs={N(-.15 * v)}:gm={N(-.21 * v)}:gh={N(-.15 * v)}:pl=1");
        Add("NOISE REDUCTION", v => $"smartblur=lr=1.45:ls={N(v)}:lt=18:cr=1.45:cs={N(v * .8)}:ct=16");
        Add("DEFINITION", v => $"unsharp=lx=11:ly=11:la={N(.70 * v)}");
        Add("SHARPNESS", v => $"unsharp=lx=3:ly=3:la={N(1.1 * v)}");
        Add("VIGNETTE", v => $"vignette=angle={N(.82 * Math.Abs(v))}:mode={(v > 0 ? "forward" : "backward")}:dither=0");
        return string.Join(',', filters);
    }
}
