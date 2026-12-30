using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace REViceEditor;

public partial class MainWindow
{
    private static Binding BindAncestorForeground() => new(nameof(Control.Foreground))
    {
        RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(RadioButton), 1)
    };

    private static UIElement? CreateCustomAdjustGlyph(string name) => name switch
    {
        "HIGHLIGHTS" => CreateHighlightsIcon(),
        "SHADOWS" => CreateShadowsIcon(),
        "CONTRAST" => CreateContrastIcon(),
        "SATURATION" => CreateSaturationIcon(),
        "VIBRANCE" => CreateVibranceIcon(),
        "TINT" => CreateTintIcon(),
        "SHARPNESS" => CreateSharpnessIcon(),
        "DEFINITION" => CreateDefinitionIcon(),
        "NOISE REDUCTION" => CreateNoiseReductionIcon(),
        "VIGNETTE" => CreateVignetteIcon(),
        _ => null
    };

    private static UIElement CreateHighlightsIcon()
    {
        // Outlined circle: solid filled right half, horizontal stripes inside left half.
        var canvas = new Canvas { Width = 20, Height = 20 };
        var fg = BindAncestorForeground();

        var clip = new EllipseGeometry(new Point(10, 10), 8, 8);
        var inner = new Canvas { Width = 20, Height = 20, Clip = clip };

        var rightHalf = new Rectangle { Width = 10, Height = 20 };
        rightHalf.SetBinding(Shape.FillProperty, fg);
        Canvas.SetLeft(rightHalf, 10);
        inner.Children.Add(rightHalf);

        foreach (double y in new[] { 4.2, 6.5, 8.8, 11.1, 13.4, 15.7 })
        {
            var bar = new Line { X1 = 1.5, Y1 = y, X2 = 10, Y2 = y, StrokeThickness = 1.25 };
            bar.SetBinding(Shape.StrokeProperty, fg);
            inner.Children.Add(bar);
        }

        var ring = new Ellipse { Width = 17, Height = 17, StrokeThickness = 1.4 };
        ring.SetBinding(Shape.StrokeProperty, fg);
        Canvas.SetLeft(ring, 1.5);
        Canvas.SetTop(ring, 1.5);

        canvas.Children.Add(inner);
        canvas.Children.Add(ring);
        return canvas;
    }

    private static UIElement CreateShadowsIcon()
    {
        // Outlined circle: empty left half, horizontal stripes inside right half.
        var canvas = new Canvas { Width = 20, Height = 20 };
        var fg = BindAncestorForeground();

        var inner = new Canvas { Width = 20, Height = 20, Clip = new EllipseGeometry(new Point(10, 10), 8, 8) };
        foreach (double y in new[] { 4.2, 6.5, 8.8, 11.1, 13.4, 15.7 })
        {
            var bar = new Line { X1 = 10, Y1 = y, X2 = 18.5, Y2 = y, StrokeThickness = 1.25 };
            bar.SetBinding(Shape.StrokeProperty, fg);
            inner.Children.Add(bar);
        }

        var ring = new Ellipse { Width = 17, Height = 17, StrokeThickness = 1.4 };
        ring.SetBinding(Shape.StrokeProperty, fg);
        Canvas.SetLeft(ring, 1.5);
        Canvas.SetTop(ring, 1.5);

        canvas.Children.Add(inner);
        canvas.Children.Add(ring);
        return canvas;
    }

    private static UIElement CreateContrastIcon()
    {
        // Outlined circle: empty left half, solid filled right half.
        var canvas = new Canvas { Width = 20, Height = 20 };
        var fg = BindAncestorForeground();

        var rightHalf = new Path
        {
            Data = Geometry.Parse("M 10,1.5 A 8.5,8.5 0 0 1 10,18.5 Z")
        };
        rightHalf.SetBinding(Shape.FillProperty, fg);

        var ring = new Ellipse { Width = 17, Height = 17, StrokeThickness = 1.5 };
        ring.SetBinding(Shape.StrokeProperty, fg);
        Canvas.SetLeft(ring, 1.5);
        Canvas.SetTop(ring, 1.5);

        canvas.Children.Add(rightHalf);
        canvas.Children.Add(ring);
        return canvas;
    }

    private static UIElement CreateSaturationIcon()
    {
        // Solid circle with horizontal rainbow gradient (purple -> blue -> cyan -> green -> yellow -> orange -> red).
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
            GradientStops =
            [
                new GradientStop(Color.FromRgb(0x9B, 0x2C, 0xFF), 0.00),
                new GradientStop(Color.FromRgb(0x2A, 0x6B, 0xFF), 0.22),
                new GradientStop(Color.FromRgb(0x00, 0xD8, 0xFF), 0.40),
                new GradientStop(Color.FromRgb(0x2D, 0xFF, 0x4B), 0.56),
                new GradientStop(Color.FromRgb(0xFF, 0xE0, 0x00), 0.72),
                new GradientStop(Color.FromRgb(0xFF, 0x7A, 0x00), 0.87),
                new GradientStop(Color.FromRgb(0xFF, 0x1E, 0x1E), 1.00)
            ]
        };
        brush.Freeze();
        return new Ellipse
        {
            Width = 17,
            Height = 17,
            Fill = brush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static UIElement CreateVibranceIcon()
    {
        // Circle of vertical rainbow stripes clipped to an ellipse (red -> orange -> yellow -> green -> cyan -> blue -> purple).
        var canvas = new Canvas
        {
            Width = 18,
            Height = 18,
            Clip = new EllipseGeometry(new Point(9, 9), 9, 9),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        Color[] colors =
        [
            Color.FromRgb(0xFF, 0x2B, 0x2B),
            Color.FromRgb(0xFF, 0x7A, 0x00),
            Color.FromRgb(0xFF, 0xC4, 0x00),
            Color.FromRgb(0xB8, 0xF0, 0x00),
            Color.FromRgb(0x2A, 0xE8, 0x4D),
            Color.FromRgb(0x00, 0xC8, 0xE8),
            Color.FromRgb(0x24, 0x78, 0xFF),
            Color.FromRgb(0x66, 0x33, 0xFF),
            Color.FromRgb(0xB0, 0x26, 0xFF)
        ];

        for (int i = 0; i < colors.Length; i++)
        {
            var stripe = new Rectangle
            {
                Width = 1.25,
                Height = 18,
                Fill = new SolidColorBrush(colors[i])
            };
            Canvas.SetLeft(stripe, i * 2.0 + 0.35);
            canvas.Children.Add(stripe);
        }

        return canvas;
    }

    private static UIElement CreateTintIcon()
    {
        // Outlined water droplet with wavy filled liquid bottom.
        var canvas = new Canvas { Width = 20, Height = 20 };
        var fg = BindAncestorForeground();

        const string dropData = "M 10,1.8 C 10,1.8 3.6,9.2 3.6,12.8 A 6.4,6.4 0 0 0 16.4,12.8 C 16.4,9.2 10,1.8 10,1.8 Z";
        var dropGeo = Geometry.Parse(dropData);

        var waveFill = new Path
        {
            Data = Geometry.Parse("M 2.5,12.2 Q 6.2,10.2 10,12.5 T 17.5,11.6 L 17.5,20 L 2.5,20 Z"),
            Clip = dropGeo
        };
        waveFill.SetBinding(Shape.FillProperty, fg);

        var outline = new Path
        {
            Data = dropGeo,
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round
        };
        outline.SetBinding(Shape.StrokeProperty, fg);

        canvas.Children.Add(waveFill);
        canvas.Children.Add(outline);
        return canvas;
    }

    private static UIElement CreateSharpnessIcon()
    {
        // Solid filled right-angled triangle (vertical right edge, horizontal bottom edge).
        var tri = new Polygon
        {
            Points = new PointCollection { new(3, 17), new(16.5, 3), new(16.5, 17) },
            StrokeThickness = 1.2,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 20,
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var fg = BindAncestorForeground();
        tri.SetBinding(Shape.FillProperty, fg);
        tri.SetBinding(Shape.StrokeProperty, fg);
        return tri;
    }

    private static UIElement CreateDefinitionIcon()
    {
        // Outlined right-angled triangle with interior perpendicular from right-angle corner to hypotenuse.
        var canvas = new Canvas { Width = 20, Height = 20 };
        var fg = BindAncestorForeground();

        var tri = new Polygon
        {
            Points = new PointCollection { new(3, 17), new(16.5, 3), new(16.5, 17) },
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round
        };
        tri.SetBinding(Shape.StrokeProperty, fg);

        var perp = new Line
        {
            X1 = 16.5,
            Y1 = 17,
            X2 = 9.9,
            Y2 = 10.1,
            StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        perp.SetBinding(Shape.StrokeProperty, fg);

        canvas.Children.Add(tri);
        canvas.Children.Add(perp);
        return canvas;
    }

    private static UIElement CreateNoiseReductionIcon()
    {
        // Outlined circle divided diagonally: top-left empty, bottom-right filled with checkerboard.
        var canvas = new Canvas { Width = 20, Height = 20 };
        var fg = BindAncestorForeground();

        var clip = new CombinedGeometry(
            GeometryCombineMode.Intersect,
            new EllipseGeometry(new Point(10, 10), 8.2, 8.2),
            Geometry.Parse("M 0,20 L 20,0 L 20,20 Z"));

        var checker = new Canvas { Width = 20, Height = 20, Clip = clip };
        const double cell = 2.0;
        for (int r = 0; r < 10; r++)
        {
            for (int c = 0; c < 10; c++)
            {
                if ((r + c) % 2 != 0) continue;
                var sq = new Rectangle { Width = cell, Height = cell };
                sq.SetBinding(Shape.FillProperty, fg);
                Canvas.SetLeft(sq, c * cell);
                Canvas.SetTop(sq, r * cell);
                checker.Children.Add(sq);
            }
        }

        var ring = new Ellipse { Width = 17, Height = 17, StrokeThickness = 1.5 };
        ring.SetBinding(Shape.StrokeProperty, fg);
        Canvas.SetLeft(ring, 1.5);
        Canvas.SetTop(ring, 1.5);

        canvas.Children.Add(checker);
        canvas.Children.Add(ring);
        return canvas;
    }

    private static UIElement CreateVignetteIcon()
    {
        // Solid outer circle outline with 12 mathematically centered, evenly spaced inner dots.
        var canvas = new Canvas { Width = 20, Height = 20 };
        var fg = BindAncestorForeground();

        const double cx = 10.0, cy = 10.0;
        var outer = new Ellipse { Width = 17, Height = 17, StrokeThickness = 1.5 };
        outer.SetBinding(Shape.StrokeProperty, fg);
        Canvas.SetLeft(outer, cx - 8.5);
        Canvas.SetTop(outer, cy - 8.5);
        canvas.Children.Add(outer);

        const int dotCount = 12;
        const double ringRadius = 4.9;
        const double dotSize = 1.45;
        for (int i = 0; i < dotCount; i++)
        {
            double angle = (2.0 * Math.PI * i) / dotCount;
            double dx = cx + Math.Cos(angle) * ringRadius - dotSize / 2.0;
            double dy = cy + Math.Sin(angle) * ringRadius - dotSize / 2.0;
            var dot = new Ellipse { Width = dotSize, Height = dotSize };
            dot.SetBinding(Shape.FillProperty, fg);
            Canvas.SetLeft(dot, dx);
            Canvas.SetTop(dot, dy);
            canvas.Children.Add(dot);
        }

        return canvas;
    }

    private static UIElement CreateCustomCropTransformIcon(string name)
    {
        var canvas = new Canvas { Width = 22, Height = 22 };
        var fg = BindAncestorForeground();

        if (name == "STRAIGHTEN")
        {
            // Solid filled circle bisected horizontally by a line extending slightly past both sides (clean center gap).
            var topHalf = new Path { Data = Geometry.Parse("M 4.5,10.0 A 6.5,6.5 0 0 1 17.5,10.0 Z") };
            var botHalf = new Path { Data = Geometry.Parse("M 4.5,12.0 A 6.5,6.5 0 0 0 17.5,12.0 Z") };
            topHalf.SetBinding(Shape.FillProperty, fg);
            botHalf.SetBinding(Shape.FillProperty, fg);

            var tickL = new Line { X1 = 1.5, Y1 = 11, X2 = 4.4, Y2 = 11, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round };
            var tickR = new Line { X1 = 17.6, Y1 = 11, X2 = 20.5, Y2 = 11, StrokeThickness = 1.4, StrokeEndLineCap = PenLineCap.Round };
            tickL.SetBinding(Shape.StrokeProperty, fg);
            tickR.SetBinding(Shape.StrokeProperty, fg);

            canvas.Children.Add(topHalf);
            canvas.Children.Add(botHalf);
            canvas.Children.Add(tickL);
            canvas.Children.Add(tickR);
            return canvas;
        }

        if (name == "VERTICAL")
        {
            // Solid filled vertical keystone trapezoid (narrower top, wider bottom) bisected vertically with extending center ticks.
            var leftHalf = new Polygon { Points = new PointCollection { new(7.2, 5.2), new(10.1, 5.2), new(10.1, 16.8), new(4.0, 16.8) } };
            var rightHalf = new Polygon { Points = new PointCollection { new(11.9, 5.2), new(14.8, 5.2), new(18.0, 16.8), new(11.9, 16.8) } };
            leftHalf.SetBinding(Shape.FillProperty, fg);
            rightHalf.SetBinding(Shape.FillProperty, fg);

            var topTick = new Line { X1 = 11, Y1 = 2.0, X2 = 11, Y2 = 5.0, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round };
            var botTick = new Line { X1 = 11, Y1 = 17.0, X2 = 11, Y2 = 20.0, StrokeThickness = 1.4, StrokeEndLineCap = PenLineCap.Round };
            topTick.SetBinding(Shape.StrokeProperty, fg);
            botTick.SetBinding(Shape.StrokeProperty, fg);

            canvas.Children.Add(leftHalf);
            canvas.Children.Add(rightHalf);
            canvas.Children.Add(topTick);
            canvas.Children.Add(botTick);
            return canvas;
        }

        // HORIZONTAL: solid filled horizontal keystone trapezoid (narrower left, wider right) bisected horizontally with extending ticks.
        var hTop = new Polygon { Points = new PointCollection { new(5.2, 7.2), new(16.8, 4.0), new(16.8, 10.1), new(5.2, 10.1) } };
        var hBot = new Polygon { Points = new PointCollection { new(5.2, 11.9), new(16.8, 11.9), new(16.8, 18.0), new(5.2, 14.8) } };
        hTop.SetBinding(Shape.FillProperty, fg);
        hBot.SetBinding(Shape.FillProperty, fg);

        var hTickL = new Line { X1 = 2.0, Y1 = 11, X2 = 5.0, Y2 = 11, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round };
        var hTickR = new Line { X1 = 17.0, Y1 = 11, X2 = 20.0, Y2 = 11, StrokeThickness = 1.4, StrokeEndLineCap = PenLineCap.Round };
        hTickL.SetBinding(Shape.StrokeProperty, fg);
        hTickR.SetBinding(Shape.StrokeProperty, fg);

        canvas.Children.Add(hTop);
        canvas.Children.Add(hBot);
        canvas.Children.Add(hTickL);
        canvas.Children.Add(hTickR);
        return canvas;
    }
}
