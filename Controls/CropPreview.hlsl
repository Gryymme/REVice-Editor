sampler2D Video : register(s0);
float4 MapX : register(c0);
float4 MapY : register(c1);
float4 MapW : register(c2);
float4 OutputBounds : register(c3);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float3 destination = float3(uv, 1);
    float2 source = float2(dot(MapX.xyz, destination), dot(MapY.xyz, destination)) / dot(MapW.xyz, destination);
    float2 inside = step(OutputBounds.xy, uv) * step(uv, OutputBounds.zw);
    return tex2D(Video, source) * inside.x * inside.y;
}
