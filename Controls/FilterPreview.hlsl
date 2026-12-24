sampler2D Video : register(s0);
float4 Tone : register(c0);   // offset, gain, S curve, midtones
float4 Color : register(c1);  // saturation, Cb shift, Cr shift, strength

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 pixel = tex2D(Video, uv);
    float3 rgb = pixel.rgb / max(pixel.a, 0.001);
    // Work in normalized BT.709 luma and chroma, matching the SDR look coefficients.
    float y = dot(rgb, float3(0.2126, 0.7152, 0.0722));
    float2 uvColor = float2((rgb.b-y)/1.8556, (rgb.r-y)/1.5748);
    float b = y*(1-y);
    float graded = saturate(Tone.x+Tone.y*y+Tone.z*b*(2*y-1)+Tone.w*b);
    float2 chroma = clamp(uvColor*Color.x+Color.yz, -0.5, 0.5);
    y = lerp(y, graded, Color.w);
    uvColor = lerp(uvColor, chroma, Color.w);
    float3 output = float3(y+1.5748*uvColor.y, y-0.187324*uvColor.x-0.468124*uvColor.y, y+1.8556*uvColor.x);
    return float4(saturate(output)*pixel.a, pixel.a);
}
