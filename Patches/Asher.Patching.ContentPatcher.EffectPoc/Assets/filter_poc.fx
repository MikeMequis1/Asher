// Minimal Reach-compatible filter used by the Effect PoC.
// The parameter names match the contract of shaders/filter in Dust.

sampler2D TextureSampler : register(s0);

float burn;
float saturation;
float r;
float g;
float b;
float brite;

float4 FilterPixel(float2 uv : TEXCOORD0) : COLOR
{
    float4 color = tex2D(TextureSampler, uv);
    float luminance = dot(color.rgb, float3(0.299, 0.587, 0.114));
    float3 tint = float3(r, g, b);
    color.rgb = lerp(luminance.xxx, color.rgb, saturation) * brite;
    color.rgb += tint * 0.01 + burn * 0.01;
    return color;
}

technique Filter
{
    pass P0
    {
        PixelShader = compile ps_2_0 FilterPixel();
    }
}
