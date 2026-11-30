#ifndef UNITY2DGEMS_FLOOR_CLIFF_EDGE_HLSL
#define UNITY2DGEMS_FLOOR_CLIFF_EDGE_HLSL

float FloorBankDistance(float2 pixel, float4 sides, float4 corners)
{
    float4 sideDistance = float4(15.0 - pixel.y, 15.0 - pixel.x, pixel.y, pixel.x);
    float4 cornerDistance = (sideDistance + sideDistance.yzwx) * 0.7071;
    float4 nearSide = lerp(16.0, sideDistance, sides);
    float4 nearCorner = lerp(16.0, cornerDistance, corners);
    float4 nearest = min(nearSide, nearCorner);
    return min(min(nearest.x, nearest.y), min(nearest.z, nearest.w));
}

half3 BlendFloorCliffEdge(half3 albedo, float distance, float2 worldPixel)
{
    float strength = distance < 1.0 ? 0.27 : distance < 2.0 ? 0.12 : distance < 3.0 ? 0.04 : 0.0;
    float fleck = frac(dot(worldPixel, float2(0.381966, 0.173205)));
    half luminance = dot(albedo, half3(0.2126, 0.7152, 0.0722));
    return lerp(albedo, luminance.xxx, strength * 0.38) * (1.0 - strength * lerp(0.94, 1.06, fleck));
}

#endif
