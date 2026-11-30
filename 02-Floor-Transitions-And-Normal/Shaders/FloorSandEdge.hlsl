#ifndef UNITY2DGEMS_FLOOR_SAND_EDGE_HLSL
#define UNITY2DGEMS_FLOOR_SAND_EDGE_HLSL

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

float FloorSandGrain(float2 grainCell)
{
    uint2 p = (uint2)(int2)grainCell;
    uint n = p.x * 1973u + p.y * 9277u + 43u;
    n = (n ^ (n >> 13)) * 1274126177u;
    return (n & 255u) / 255.0;
}

half3 BlendFloorSandEdge(half3 albedo, float2 pixel, float4 sides, float4 corners, float2 worldPixel)
{
    if (!any(sides) && !any(corners)) return albedo;

    // World-locked integer pixel grain lets thin sand deposits continue seamlessly across tile seams.
    float grain = FloorSandGrain(floor(worldPixel * 0.5));
    float fineGrain = FloorSandGrain(worldPixel);
    float4 sideDistance = float4(15.0 - pixel.y, 15.0 - pixel.x, pixel.y, pixel.x);
    float4 sideDust = sides * (step(sideDistance, 0.0) * lerp(0.28, 0.48, grain)
        + (step(sideDistance, 1.0) - step(sideDistance, 0.0)) * lerp(0.045, 0.17, step(0.55, fineGrain)));

    float4 cornerDistance = sideDistance + sideDistance.yzwx;
    float4 cornerDust = corners * (step(cornerDistance, 0.0) * lerp(0.25, 0.46, fineGrain)
        + (step(cornerDistance, 2.0) - step(cornerDistance, 0.0)) * lerp(0.055, 0.14, grain));

    float4 dust = max(sideDust, cornerDust);
    half amount = max(max(dust.x, dust.y), max(dust.z, dust.w));
    half3 sandTint = half3(0.91, 0.84, 0.64);
#ifndef UNITY_COLORSPACE_GAMMA
    sandTint = SRGBToLinear(sandTint);
#endif
    return lerp(albedo * (1.0 - amount * 0.12), sandTint, amount * 0.82);
}

#endif
