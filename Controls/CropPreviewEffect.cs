using System.Windows;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using REViceEditor.Export;
using static REViceEditor.Export.CropGeometry;

namespace REViceEditor.Controls;

internal sealed class CropPreviewEffect : ShaderEffect
{
    private static readonly PixelShader Shader = new()
    {
        UriSource = new Uri("pack://application:,,,/REViceEditor;component/Controls/CropPreview.ps")
    };

    private static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty("Input", typeof(CropPreviewEffect), 0, SamplingMode.Bilinear);
    private static readonly DependencyProperty MapXProperty = RegisterConstant("MapX", 0);
    private static readonly DependencyProperty MapYProperty = RegisterConstant("MapY", 1);
    private static readonly DependencyProperty MapWProperty = RegisterConstant("MapW", 2);
    private static readonly DependencyProperty OutputBoundsProperty = RegisterConstant("OutputBounds", 3);

    private static DependencyProperty RegisterConstant(string name, int index) =>
        DependencyProperty.Register(name, typeof(Point4D), typeof(CropPreviewEffect),
            new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(index)));

    internal CropPreviewEffect()
    {
        PixelShader = Shader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(MapXProperty);
        UpdateShaderValue(MapYProperty);
        UpdateShaderValue(MapWProperty);
        UpdateShaderValue(OutputBoundsProperty);
    }

    internal void SetGeometry(CropState crop, double displayAspect, Rect input, Rect output)
    {
        // Convert the fitted output to the retained source rectangle before undoing
        // the geometry, then map the resulting video coordinates back to the sampler.
        var region = crop.Region;
        var toOutput = new Projection(1 / output.Width, 0, -output.X / output.Width,
            0, 1 / output.Height, -output.Y / output.Height, 0, 0, 1);
        var toCrop = new Projection(region.Width, 0, region.X, 0, region.Height, region.Y, 0, 0, 1);
        var toSurface = new Projection(input.Width, 0, input.X, 0, input.Height, input.Y, 0, 0, 1);
        var map = toSurface * PreviewProjection(crop, displayAspect) * toCrop * InverseOrientation(crop) * toOutput;
        SetValue(MapXProperty, new Point4D(map.A, map.B, map.C, 0));
        SetValue(MapYProperty, new Point4D(map.D, map.E, map.F, 0));
        SetValue(MapWProperty, new Point4D(map.G, map.H, map.I, 0));
        SetValue(OutputBoundsProperty, new Point4D(output.Left, output.Top, output.Right, output.Bottom));
    }
}
