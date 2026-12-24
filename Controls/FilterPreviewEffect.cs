using System.Windows;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using REViceEditor.Export;

namespace REViceEditor.Controls;

internal sealed class FilterPreviewEffect : ShaderEffect
{
    private static readonly PixelShader Shader = new()
    {
        UriSource = new Uri("pack://application:,,,/REViceEditor;component/Controls/FilterPreview.ps")
    };

    private static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty("Input", typeof(FilterPreviewEffect), 0);
    private static readonly DependencyProperty ToneProperty = DependencyProperty.Register(
        "Tone", typeof(Point4D), typeof(FilterPreviewEffect), new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(0)));
    private static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        "Color", typeof(Point4D), typeof(FilterPreviewEffect), new UIPropertyMetadata(new Point4D(), PixelShaderConstantCallback(1)));

    public FilterPreviewEffect()
    {
        PixelShader = Shader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(ToneProperty);
        UpdateShaderValue(ColorProperty);
    }

    internal void SetLook(FilterLooks.Look look, double strength)
    {
        SetValue(ToneProperty, new Point4D(look.Offset, look.Gain, look.Contrast, look.Mids));
        SetValue(ColorProperty, new Point4D(look.Saturation, look.Blue / 224.0, look.Red / 224.0, strength));
    }
}
