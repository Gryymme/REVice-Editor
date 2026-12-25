namespace REViceEditor.Export;

internal readonly record struct CropRegion(double X, double Y, double Width, double Height)
{
    internal static readonly CropRegion Full = new(0, 0, 1, 1);
    internal double Right => X + Width;
    internal double Bottom => Y + Height;

    internal static CropRegion Fit(double ratio)
    {
        double width = Math.Min(1, ratio), height = Math.Min(1, 1 / ratio);
        return new((1 - width) / 2, (1 - height) / 2, width, height);
    }

    internal CropRegion Drag(string handle, double dx, double dy, double? ratio, double minWidth, double minHeight)
    {
        if (handle == "MOVE")
            return this with { X = Math.Clamp(X + dx, 0, Math.Max(0, 1 - Width)), Y = Math.Clamp(Y + dy, 0, Math.Max(0, 1 - Height)) };

        double minW = Math.Min(Width, minWidth), minH = Math.Min(Height, minHeight);
        bool left = handle.Contains('L'), right = handle.Contains('R');
        bool top = handle.Contains('T'), bottom = handle.Contains('B');
        double x = left ? Math.Clamp(X + dx, 0, Right - minW) : X;
        double y = top ? Math.Clamp(Y + dy, 0, Bottom - minH) : Y;
        double farX = right ? Math.Clamp(Right + dx, X + minW, 1) : Right;
        double farY = bottom ? Math.Clamp(Bottom + dy, Y + minH, 1) : Bottom;
        if (ratio is not { } r) return new(x, y, farX - x, farY - y);

        bool horizontal = left || right, vertical = top || bottom;
        double centerX = X + Width / 2, centerY = Y + Height / 2;
        double anchorX = left ? Right : X, anchorY = top ? Bottom : Y;
        double maxWidth = horizontal ? (left ? anchorX : 1 - anchorX) : 2 * Math.Min(centerX, 1 - centerX);
        double maxHeight = vertical ? (top ? anchorY : 1 - anchorY) : 2 * Math.Min(centerY, 1 - centerY);
        double proposedWidth = horizontal ? Width + (left ? -dx : dx) : (Height + (top ? -dy : dy)) * r;
        if (horizontal && vertical)
        {
            double heightWidth = (Height + (top ? -dy : dy)) * r;
            if (Math.Abs(heightWidth - Width) > Math.Abs(proposedWidth - Width)) proposedWidth = heightWidth;
        }
        double max = Math.Min(maxWidth, maxHeight * r);
        double newWidth = Math.Clamp(proposedWidth, Math.Min(max, Math.Max(minW, minH * r)), max);
        double newHeight = newWidth / r;
        return new(horizontal ? (left ? anchorX - newWidth : anchorX) : centerX - newWidth / 2,
            vertical ? (top ? anchorY - newHeight : anchorY) : centerY - newHeight / 2, newWidth, newHeight);
    }
}

internal sealed record CropState(string Preset, CropRegion Region, double? Ratio = null,
    double Straighten = 0, double Vertical = 0, double Horizontal = 0,
    string Unit = "Ratio", string CustomWidth = "", string CustomHeight = "",
    int QuarterTurns = 0, bool Mirrored = false)
{
    internal static readonly CropState Default = new("FREE", CropRegion.Full);
    internal bool SwapsAxes => QuarterTurns % 2 != 0;
    internal bool IsEdited => Region != CropRegion.Full || Straighten != 0 || Vertical != 0 || Horizontal != 0 ||
        QuarterTurns != 0 || Mirrored;
    internal double? InDisplayAxes(double? ratio) => SwapsAxes && ratio is { } r ? 1 / r : ratio;

    // Crop coordinates stay in the pre-orientation image so repeated turns are lossless.
    internal CropRegion DisplayRegion => Mirror(Rotate(Region, QuarterTurns));
    internal CropRegion ToSourceRegion(CropRegion display) => Rotate(Mirror(display), (4 - QuarterTurns) % 4);

    private CropRegion Mirror(CropRegion r) => Mirrored ? r with { X = Math.Max(0, 1 - r.Right) } : r;

    private static CropRegion Rotate(CropRegion r, int turns) => turns switch
    {
        1 => new(r.Y, Math.Max(0, 1 - r.Right), r.Height, r.Width),
        2 => new(Math.Max(0, 1 - r.Right), Math.Max(0, 1 - r.Bottom), r.Width, r.Height),
        3 => new(Math.Max(0, 1 - r.Bottom), r.X, r.Height, r.Width),
        _ => r
    };

    internal double Angle(string name) => name switch
    {
        "STRAIGHTEN" => Straighten, "VERTICAL" => Vertical, "HORIZONTAL" => Horizontal, _ => 0
    };

    internal CropState WithAngle(string name, double value) => name switch
    {
        "STRAIGHTEN" => this with { Straighten = value },
        "VERTICAL" => this with { Vertical = value },
        "HORIZONTAL" => this with { Horizontal = value },
        _ => this
    };
}

internal static class CropGeometry
{
    internal readonly record struct Coordinate(double X, double Y);

    // Inverse map from the output canvas to the source image in normalized coordinates.
    internal readonly record struct Projection(
        double A, double B, double C, double D, double E, double F, double G, double H, double I)
    {
        internal static readonly Projection Identity = new(1, 0, 0, 0, 1, 0, 0, 0, 1);

        public static Projection operator *(Projection left, Projection right) => new(
            left.A * right.A + left.B * right.D + left.C * right.G,
            left.A * right.B + left.B * right.E + left.C * right.H,
            left.A * right.C + left.B * right.F + left.C * right.I,
            left.D * right.A + left.E * right.D + left.F * right.G,
            left.D * right.B + left.E * right.E + left.F * right.H,
            left.D * right.C + left.E * right.F + left.F * right.I,
            left.G * right.A + left.H * right.D + left.I * right.G,
            left.G * right.B + left.H * right.E + left.I * right.H,
            left.G * right.C + left.H * right.F + left.I * right.I);
    }

    private readonly record struct SourceQuad(Coordinate TopLeft, Coordinate TopRight, Coordinate BottomLeft, Coordinate BottomRight)
    {
        internal Projection ToProjection()
        {
            var (tl, tr, bl, br) = this;
            double dx1 = tr.X - br.X, dx2 = bl.X - br.X, dx3 = tl.X - tr.X - bl.X + br.X;
            double dy1 = tr.Y - br.Y, dy2 = bl.Y - br.Y, dy3 = tl.Y - tr.Y - bl.Y + br.Y;
            double determinant = dx1 * dy2 - dx2 * dy1;
            double g = (dx3 * dy2 - dx2 * dy3) / determinant;
            double h = (dx1 * dy3 - dx3 * dy1) / determinant;
            return new(tr.X * (1 + g) - tl.X, bl.X * (1 + h) - tl.X, tl.X,
                tr.Y * (1 + g) - tl.Y, bl.Y * (1 + h) - tl.Y, tl.Y, g, h, 1);
        }

        internal string ToFilter()
        {
            static string Corner(int i, Coordinate p) =>
                $"x{i}={ExportTools.Number(p.X)}*W:y{i}={ExportTools.Number(p.Y)}*H";
            return $"perspective=sense=source:{Corner(0, TopLeft)}:{Corner(1, TopRight)}:{Corner(2, BottomLeft)}:{Corner(3, BottomRight)}";
        }
    }

    private static (double Cos, double Sin) Rotation(double degrees)
    {
        double radians = degrees * Math.PI / 180;
        return (Math.Cos(radians), Math.Sin(radians));
    }

    // The perspective filter takes source corners. Insetting one source edge makes
    // the opposite edge look farther away in the output.
    private static SourceQuad VerticalQuad(double value)
    {
        double inset = Math.Tan(Math.Abs(value) * Math.PI / 180) * .4;
        double top = value < 0 ? inset : 0, bottom = value > 0 ? inset : 0;
        return new(new(top, 0), new(1 - top, 0), new(bottom, 1), new(1 - bottom, 1));
    }

    private static SourceQuad HorizontalQuad(double value)
    {
        double inset = Math.Tan(Math.Abs(value) * Math.PI / 180) * .4;
        double left = value < 0 ? inset : 0, right = value > 0 ? inset : 0;
        return new(new(0, left), new(1, right), new(0, 1 - left), new(1, 1 - right));
    }

    internal static Projection PreviewProjection(CropState crop, double displayAspect)
    {
        var result = Projection.Identity;
        if (crop.Straighten != 0)
        {
            var (cos, sin) = Rotation(crop.Straighten);
            double scale = cos + Math.Abs(sin) * Math.Max(displayAspect, 1 / displayAspect);
            double a = cos / scale, b = sin / (scale * displayAspect), d = -sin * displayAspect / scale;
            result = new(a, b, (1 - a - b) / 2, d, a, (1 - d - a) / 2, 0, 0, 1);
        }
        if (crop.Vertical != 0) result *= VerticalQuad(crop.Vertical).ToProjection();
        if (crop.Horizontal != 0) result *= HorizontalQuad(crop.Horizontal).ToProjection();
        return result;
    }

    internal static Projection InverseOrientation(CropState crop)
    {
        var turn = crop.QuarterTurns switch
        {
            1 => new Projection(0, -1, 1, 1, 0, 0, 0, 0, 1),
            2 => new Projection(-1, 0, 1, 0, -1, 1, 0, 0, 1),
            3 => new Projection(0, 1, 0, -1, 0, 1, 0, 0, 1),
            _ => Projection.Identity
        };
        return crop.Mirrored ? turn * new Projection(-1, 0, 1, 0, 1, 0, 0, 0, 1) : turn;
    }

    internal static string Compose(string grade, CropState? crop)
    {
        if (crop == null || !crop.IsEdited) return grade;
        var stages = new List<string> { grade.Length == 0 ? AdjustmentFilters.WorkingFormat : grade,
            "scale=w='max(1,round(iw*sar))':h=ih,setsar=1" };
        static string N(double value) => ExportTools.Number(value);
        if (crop.Straighten != 0)
        {
            var (cos, sin) = Rotation(crop.Straighten);
            string c = N(cos), s = N(sin), a = N(Math.Abs(sin));
            string scale = $"max({c}+{a}*H/W,{c}+{a}*W/H)";
            string Corner(int index, string x, string y) =>
                $"x{index}='W/2+(({c})*({x})+({s})*({y}))/(2*{scale})':" +
                $"y{index}='H/2+(-({s})*({x})+({c})*({y}))/(2*{scale})'";
            stages.Add("perspective=sense=source:" + string.Join(':',
                Corner(0, "-W", "-H"), Corner(1, "W", "-H"), Corner(2, "-W", "H"), Corner(3, "W", "H")));
        }
        if (crop.Vertical != 0) stages.Add(VerticalQuad(crop.Vertical).ToFilter());
        if (crop.Horizontal != 0) stages.Add(HorizontalQuad(crop.Horizontal).ToFilter());
        if (crop.Region != CropRegion.Full)
        {
            var rect = crop.Region;
            stages.Add($"crop=w='max(1,round(iw*{N(rect.Width)}))':h='max(1,round(ih*{N(rect.Height)}))':" +
                $"x='round(iw*{N(Math.Max(0, rect.X))})':y='round(ih*{N(Math.Max(0, rect.Y))})':exact=1");
        }
        switch (crop.QuarterTurns)
        {
            case 1: stages.Add("transpose=cclock"); break;
            case 2: stages.Add("hflip,vflip"); break;
            case 3: stages.Add("transpose=clock"); break;
        }
        if (crop.Mirrored) stages.Add("hflip");
        return string.Join(',', stages);
    }

    internal static (int Width, int Height) Canvas(TrackInfo track, CropState? crop)
    {
        double sar = ExportTools.Rate(track.SampleAspectRatio.Replace(':', '/'));
        bool turned = Math.Abs(track.Rotation % 180) > 45;
        int width = turned ? track.Height : track.Width;
        int height = turned ? track.Width : track.Height;
        if (crop?.IsEdited != true) return (width, height);
        if (sar > 0) width = (int)Math.Round(width * (turned ? 1 / sar : sar), MidpointRounding.AwayFromZero);
        width = Math.Max(1, (int)Math.Floor(width * crop.Region.Width + .5));
        height = Math.Max(1, (int)Math.Floor(height * crop.Region.Height + .5));
        if (crop.SwapsAxes) (width, height) = (height, width);
        return (width + width % 2, height + height % 2);
    }
}
