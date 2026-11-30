#ifndef UNITY2DGEMS_FLOOR_CONNECTIONS_HLSL
#define UNITY2DGEMS_FLOOR_CONNECTIONS_HLSL

#include "FloorSandEdge.hlsl"
#include "FloorCliffEdge.hlsl"

TEXTURE2D(_FloorConnections);
SAMPLER(sampler_FloorConnections);
float4x4 _FloorConnectionWorldToGrid;
float4 _FloorConnectionSize;
float _FloorConnectionEnabled;

float4 FloorConnectionCell(float2 cell)
{
    if (any(cell < 0.0) || any(cell >= _FloorConnectionSize.xy))
        return float4(0.0, 0.0, 0.0, 255.0);
    return floor(SAMPLE_TEXTURE2D_LOD(_FloorConnections, sampler_FloorConnections,
        (cell + 0.5) * _FloorConnectionSize.zw, 0) * 255.0 + 0.5);
}

float4 FloorConnectionFlags(float packed)
{
    return fmod(floor(packed / float4(1.0, 2.0, 4.0, 8.0)), 2.0);
}

void ApplyFloorConnections(inout half3 albedo, float3 worldPos, out bool cliffRim)
{
    cliffRim = false;
    if (_FloorConnectionEnabled < 0.5) return;

    float2 grid = mul(_FloorConnectionWorldToGrid, float4(worldPos, 1.0)).xy;
    float2 worldPixel = floor((grid + 0.5) * 16.0);
    float2 cell = floor(worldPixel / 16.0);
    float2 pixel = worldPixel - cell * 16.0;
    float4 data = FloorConnectionCell(cell);

    clip(data.a - 0.5);

    if (data.g > 0.0)
    {
        albedo = BlendFloorSandEdge(
            albedo, pixel,
            FloorConnectionFlags(data.g),
            FloorConnectionFlags(floor(data.g / 16.0)),
            worldPixel);
    }

    if (data.b > 0.0)
    {
        float cliffDist = FloorBankDistance(
            pixel,
            FloorConnectionFlags(data.b),
            FloorConnectionFlags(floor(data.b / 16.0)));

        cliffRim = data.r == 0.0 || cliffDist < FloorBankDistance(
            pixel,
            FloorConnectionFlags(data.r),
            FloorConnectionFlags(floor(data.r / 16.0)));

        if (cliffRim)
            albedo = BlendFloorCliffEdge(albedo, cliffDist, worldPixel);
    }
}

#endif
