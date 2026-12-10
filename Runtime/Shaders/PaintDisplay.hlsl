#include "PaintColor.hlsl"

float PaintAlpha(float baseAlpha, float mask, float mode)
{
    if (mode < .5) return min(baseAlpha, mask);
    if (mode < 1.5) return baseAlpha * mask;
    return baseAlpha;
}

float3 PaintComposite(float3 baseRgb, float4 paint, float3 tint)
{
    #ifdef UNITY_COLORSPACE_GAMMA
    baseRgb = PaintSRGBToLinear(baseRgb);
    tint = PaintSRGBToLinear(tint);
    #endif
    float3 result = (paint.rgb + baseRgb * (1 - paint.a)) * tint;
    #ifdef UNITY_COLORSPACE_GAMMA
    result = PaintLinearToSRGB(result);
    #endif
    return result;
}