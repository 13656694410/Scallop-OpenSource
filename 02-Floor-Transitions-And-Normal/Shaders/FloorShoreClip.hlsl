#ifndef UNITY2DGEMS_FLOOR_SHORE_CLIP_HLSL
#define UNITY2DGEMS_FLOOR_SHORE_CLIP_HLSL

// Self-contained dual-grid water mask uniforms (shared with 03-2D-Pixel-Water-Shader)
#ifndef UNITY2DGEMS_WATER_SURFACE_UNIFORMS
#define UNITY2DGEMS_WATER_SURFACE_UNIFORMS
TEXTURE2D(_SurfaceIndices); SAMPLER(sampler_SurfaceIndices);
TEXTURE2D(_SurfaceMasks);   SAMPLER(sampler_SurfaceMasks);
float4x4 _SurfaceWorldToGrid;
float4 _SurfaceSize;     // xy = logical map size, zw = dual-grid display size
float4 _SurfaceMaskSize; // xy = mask atlas pixel dimensions
float _SurfaceEnabled;

float2 SurfaceGrid(float3 world) { return mul(_SurfaceWorldToGrid, float4(world, 1.0)).xy; }
bool SurfaceDisplayCellValid(float2 cell) { return all(cell >= 0.0) && all(cell < _SurfaceSize.zw); }
float2 SurfaceDisplayIndex(float2 cell)
{
    return floor(SAMPLE_TEXTURE2D(_SurfaceIndices, sampler_SurfaceIndices, (cell + 0.5) / _SurfaceSize.zw).rg * 255.0 + 0.5);
}
float4 SurfaceDisplayMask(float2 index, float2 pixel)
{
    return SAMPLE_TEXTURE2D(_SurfaceMasks, sampler_SurfaceMasks, (index * 16.0 + pixel + 0.5) / _SurfaceMaskSize.xy);
}
#endif

float _FloorWaterEdge;

float2 FloorWaterIndex(float2 cell)
{
    return SurfaceDisplayCellValid(cell) ? SurfaceDisplayIndex(cell) : float2(0.0, 0.0);
}

// R = water interior, B = shoreline bank stone silhouette.
// Clipping against max(R, B) trims rectangular floor tiles flush behind curved shoreline stones with zero custom tiles.
float FloorShoreMask(float2 index, float2 pixel)
{
    float4 mask = SurfaceDisplayMask(index, pixel);
    return max(mask.r, mask.b);
}

float FloorBlockedAt(float2 cell, float2 index, float2 pixel)
{
    if (any(pixel < 0.0) || any(pixel >= 16.0))
    {
        float2 adjacent = floor(pixel / 16.0);
        pixel -= adjacent * 16.0;
        index = FloorWaterIndex(cell + adjacent);
    }
    return any(index > 0.0) ? FloorShoreMask(index, pixel) : 0.0;
}

void FloorWaterPixel(float3 positionWS, out float2 cell, out float2 pixel)
{
    float2 worldPixel = floor(SurfaceGrid(positionWS) * 16.0);
    float2 tile = floor(worldPixel / 16.0);
    cell = tile + 1.0;
    pixel = worldPixel - tile * 16.0;
}

float FloorWaterRing(float2 cell, float2 index, float2 pixel, float distance)
{
    return max(
        max(FloorBlockedAt(cell, index, pixel + float2(distance, 0.0)),
            FloorBlockedAt(cell, index, pixel - float2(distance, 0.0))),
        max(FloorBlockedAt(cell, index, pixel + float2(0.0, distance)),
            FloorBlockedAt(cell, index, pixel - float2(0.0, distance))));
}

float FloorWaterOuterRay(float2 cell, float2 index, float2 pixel, float2 direction)
{
    float2 neighborStep = floor((pixel + direction * 5.0) / 16.0);
    float2 neighbor = any(neighborStep) ? FloorWaterIndex(cell + neighborStep) : index;
    if (!any(max(index, neighbor) > 0.0)) return 0.0;

    [unroll]
    for (int d = 3; d <= 5; ++d)
    {
        float2 samplePixel = pixel + direction * d;
        float2 stepCell = floor(samplePixel / 16.0);
        float2 sampleIndex = any(stepCell) ? neighbor : index;
        if (any(sampleIndex > 0.0) && FloorShoreMask(sampleIndex, samplePixel - stepCell * 16.0) > 0.5)
            return 0.26 - (d - 3) * 0.06;
    }
    return 0.0;
}

half3 ApplyFloorShoreClipAndDampLip(half3 albedo, float3 positionWS)
{
    if (_FloorWaterEdge < 0.5 || _SurfaceEnabled < 0.5) return albedo;

    float2 cell, pixel;
    FloorWaterPixel(positionWS, cell, pixel);
    float2 index = FloorWaterIndex(cell);

    if (!any(index > 0.0))
    {
        float2 seam = step(11.0, pixel) - (1.0 - step(5.0, pixel));
        float2 nearIndex = 0.0;
        if (seam.x != 0.0) nearIndex = FloorWaterIndex(cell + float2(seam.x, 0.0));
        if (seam.y != 0.0) nearIndex = max(nearIndex, FloorWaterIndex(cell + float2(0.0, seam.y)));
        if (all(seam != 0.0) && !any(nearIndex > 0.0)) nearIndex = FloorWaterIndex(cell + seam);
        if (!any(nearIndex > 0.0)) return albedo;
    }

    clip(0.5 - FloorBlockedAt(cell, index, pixel));

    float contact = FloorWaterRing(cell, index, pixel, 1.0);
    if (contact < 0.5)
    {
        float diagonal = max(
            max(FloorBlockedAt(cell, index, pixel + float2(1.0, 1.0)),
                FloorBlockedAt(cell, index, pixel + float2(1.0, -1.0))),
            max(FloorBlockedAt(cell, index, pixel + float2(-1.0, 1.0)),
                FloorBlockedAt(cell, index, pixel + float2(-1.0, -1.0))));
        contact = 0.45 * max(diagonal, FloorWaterRing(cell, index, pixel, 2.0));
        if (contact < 0.01)
        {
            contact = max(
                max(FloorWaterOuterRay(cell, index, pixel, float2(1.0, 0.0)),
                    FloorWaterOuterRay(cell, index, pixel, float2(-1.0, 0.0))),
                max(FloorWaterOuterRay(cell, index, pixel, float2(0.0, 1.0)),
                    FloorWaterOuterRay(cell, index, pixel, float2(0.0, -1.0))));
        }
    }

    // Subtle 1..5px damp lip on the dry shore side
    half luminance = dot(albedo, half3(0.2126, 0.7152, 0.0722));
    return lerp(albedo, luminance.xxx, contact * 0.16) * (1.0 - contact * 0.25);
}

#endif
