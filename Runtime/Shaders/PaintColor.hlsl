#ifndef RISEON_PAINT_COLOR_INCLUDED
#define RISEON_PAINT_COLOR_INCLUDED

float3 PaintSRGBToLinear(float3 value)
{
    value = saturate(value);
    float3 low = value / 12.92;
    float3 high = pow((value + .055) / 1.055, 2.4);
    return lerp(low, high, step(.04045, value));
}

float3 PaintLinearToSRGB(float3 value)
{
    value = saturate(value);
    float3 low = value * 12.92;
    float3 high = 1.055 * pow(value, 1.0 / 2.4) - .055;
    return lerp(low, high, step(.0031308, value));
}

#endif
