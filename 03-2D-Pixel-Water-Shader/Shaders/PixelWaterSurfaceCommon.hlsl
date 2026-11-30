#ifndef UNITY2DGEMS_PIXEL_WATER_SURFACE_HLSL
#define UNITY2DGEMS_PIXEL_WATER_SURFACE_HLSL

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

#ifndef UNITY2DGEMS_WATER_SURFACE_UNIFORMS
#define UNITY2DGEMS_WATER_SURFACE_UNIFORMS
TEXTURE2D(_SurfaceIndices); SAMPLER(sampler_SurfaceIndices);
TEXTURE2D(_SurfaceMasks);   SAMPLER(sampler_SurfaceMasks);
float4x4 _SurfaceWorldToGrid;
float4 _SurfaceSize;
float4 _SurfaceMaskSize;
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

TEXTURE2D(_SurfaceField);     SAMPLER(sampler_SurfaceField);
TEXTURE2D(_SurfaceOccupancy); SAMPLER(sampler_SurfaceOccupancy);
float4 _SurfaceWeather; // x = wetness [0..1], y = timeSeconds, z = basinSeed

float SurfaceHash(int2 p, uint seed)
{
    uint n = (uint)p.x * 1973u + (uint)p.y * 9277u + seed * 26699u;
    n = (n ^ (n >> 13)) * 1274126177u;
    return (n & 65535u) / 65535.0;
}

float SurfaceNoise(float2 p, uint seed)
{
    int2 k = (int2)floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(
        lerp(SurfaceHash(k, seed), SurfaceHash(k + int2(1, 0), seed), f.x),
        lerp(SurfaceHash(k + int2(0, 1), seed), SurfaceHash(k + int2(1, 1), seed), f.x),
        f.y);
}

float SurfaceBasin(float2 p)
{
    uint seed = (uint)_SurfaceWeather.z;
    return 0.72 * SurfaceNoise(p * 0.32, seed) + 0.28 * SurfaceNoise(p * 0.79, seed + 17u);
}

float4 SurfaceMask(float2 p)
{
    float2 cell = floor(p + 1.0);
    float2 pixel = min(15.0, floor(frac(p + 1.0) * 16.0));
    return SurfaceDisplayMask(SurfaceDisplayIndex(cell), pixel)
        * (SurfaceDisplayCellValid(cell) ? 1.0 : 0.0) * _SurfaceEnabled;
}

float4 SurfaceField(float2 p)
{
    return SAMPLE_TEXTURE2D(_SurfaceField, sampler_SurfaceField, (p + 0.5) / _SurfaceSize.xy);
}

float2 SurfaceOccupancy(float2 p)
{
    float2 cell = floor(p + 0.5);
    float valid = all(cell >= 0.0) && all(cell < _SurfaceSize.xy) ? 1.0 : 0.0;
    return SAMPLE_TEXTURE2D(_SurfaceOccupancy, sampler_SurfaceOccupancy, (cell + 0.5) / _SurfaceSize.xy).rg * valid;
}

float SurfacePuddle(float2 p, float waterMask)
{
    if (_SurfaceWeather.x <= 0.12) return 0.0;
    float level = lerp(0.26, 0.51, saturate(_SurfaceWeather.x));
    return saturate((level - SurfaceBasin(p)) / 0.035)
        * saturate((_SurfaceWeather.x - 0.12) * 2.0)
        * SurfaceOccupancy(p).r * (1.0 - waterMask) * _SurfaceEnabled;
}

float3 SurfaceColor(float3 c)
{
#ifndef UNITY_COLORSPACE_GAMMA
    return SRGBToLinear(c);
#else
    return c;
#endif
}

float SurfaceCaustic(float2 p, float t)
{
    p += float2(0.10 * sin(p.y * 0.8 + t * 0.55), 0.13 * cos(p.x * 0.7 - t * 0.43));
    int2 cell = (int2)floor(p);
    float2 f = frac(p);
    float first = 100.0, second = 100.0;
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int x = -1; x <= 1; x++)
    {
        int2 off = int2(x, y);
        float2 delta = off + 0.2 + 0.6 * float2(SurfaceHash(cell + off, 31u), SurfaceHash(cell + off, 97u)) - f;
        float d = dot(delta, delta);
        second = min(second, max(first, d));
        first = min(first, d);
    }
    float edge = sqrt(second) - sqrt(first);
    return pow(saturate(1.0 - edge / 0.08), 2.0);
}

float SurfaceWaterKind(float2 p)
{
    float2 cell = floor(p + 0.5);
    float kind = floor(SAMPLE_TEXTURE2D_LOD(_SurfaceField, sampler_SurfaceOccupancy, (cell + 0.5) / _SurfaceSize.xy, 0).a * 255.0 + 0.5);
    if (kind > 0.5) return kind;

    float2 b = floor(p);
    float k00 = floor(SAMPLE_TEXTURE2D_LOD(_SurfaceField, sampler_SurfaceOccupancy, (b + float2(0.5, 0.5)) / _SurfaceSize.xy, 0).a * 255.0 + 0.5);
    float k10 = floor(SAMPLE_TEXTURE2D_LOD(_SurfaceField, sampler_SurfaceOccupancy, (b + float2(1.5, 0.5)) / _SurfaceSize.xy, 0).a * 255.0 + 0.5);
    float k01 = floor(SAMPLE_TEXTURE2D_LOD(_SurfaceField, sampler_SurfaceOccupancy, (b + float2(0.5, 1.5)) / _SurfaceSize.xy, 0).a * 255.0 + 0.5);
    float k11 = floor(SAMPLE_TEXTURE2D_LOD(_SurfaceField, sampler_SurfaceOccupancy, (b + float2(1.5, 1.5)) / _SurfaceSize.xy, 0).a * 255.0 + 0.5);
    return max(max(k00, k10), max(k01, k11));
}

float3 EvaluatePixelWaterOrWetGround(float3 baseColor, float3 worldPos)
{
    if (_SurfaceEnabled < 0.5) return baseColor;

    // Quantize to 16-PPU world pixel centers so waves, caustics, and puddles lock cleanly to pixel art!
    float2 p = (floor(SurfaceGrid(worldPos) * 16.0) + 0.5) / 16.0;
    float4 mask = SurfaceMask(p);
    float t = _SurfaceWeather.y;

    if (mask.r > 0.5)
    {
        float4 field = SurfaceField(p);
        float depth = field.r * 31.875;
        float kind = SurfaceWaterKind(p); // 1 = calm inland lake, 2 = river, 3 = ocean
        float isLake = step(0.5, kind) * step(kind, 1.5);
        float activeRipples = 1.0 - isLake;
        float coast = field.g * activeRipples;

        float deep = smoothstep(1.7, 10.0, depth);
        float3 sea = lerp(SurfaceColor(float3(0.078, 0.63, 0.70)), SurfaceColor(float3(0.028, 0.365, 0.553)), deep);
        float bedGrain = SurfaceHash((int2)floor(p * 16.0), (uint)_SurfaceWeather.z);
        float3 bed = SurfaceColor(float3(0.68, 0.79, 0.63)) * (0.93 + 0.08 * bedGrain);
        sea = lerp(sea, bed, exp(-depth / 3.1) * 0.84);

        float3 river = lerp(SurfaceColor(float3(0.25, 0.48, 0.48)), SurfaceColor(float3(0.09, 0.28, 0.34)), smoothstep(0.0, 5.0, depth));
        float cloud = SurfaceNoise(p * 0.30 + float2(t * 0.025, -t * 0.014), 123u);
        float3 water = lerp(river, sea, coast) * lerp(0.94 + cloud * 0.12, 0.97 + cloud * 0.06, isLake);

        float caustic = SurfaceCaustic(p * 0.65, t) * exp(-depth / 5.0) * (0.025 + 0.025 * coast) * activeRipples;
        water += SurfaceColor(float3(0.60, 0.85, 0.73)) * caustic;

        float shimmer = pow(saturate(sin(p.x * 7.1 + p.y * 9.7 + t * 0.8)), 18.0)
            * smoothstep(0.65, 0.94, SurfaceNoise(p * 2.7 + t * 0.055, 71u)) * activeRipples;
        water += SurfaceColor(float3(0.45, 0.78, 0.80)) * shimmer * 0.035;

        float foam = 0.0;
        [unroll] for (int k = 0; k < 2; k++)
        {
            float cycle = frac(t * 0.22 + k * 0.52);
            float front = (1.0 - cycle) * 1.6 + 0.07 * sin(p.y * 1.4 + t);
            foam += exp(-pow((depth - front) * 17.0, 2.0)) * pow(sin(cycle * 3.141593), 1.4);
        }
        float oceanWaves = SAMPLE_TEXTURE2D(_SurfaceField, sampler_SurfaceOccupancy, (floor(p + 0.5) + 0.5) / _SurfaceSize.xy).b;
        foam *= oceanWaves * activeRipples * (0.25 + 0.35 * SurfaceNoise(p * 1.7, 83u));
        water = lerp(water, SurfaceColor(float3(0.86, 0.96, 0.86)), saturate(foam) * 0.55);
        return lerp(baseColor, water, mask.g);
    }

    // Dry/rainy ground wetness + stationary procedural puddle basins
    float wet = _SurfaceWeather.x * SurfaceOccupancy(p).r;
    float3 damp = baseColor * lerp(float3(1.0, 1.0, 1.0), float3(0.80, 0.87, 0.91), wet);
    float puddle = SurfacePuddle(p, mask.r);
    float3 pool = lerp(damp, SurfaceColor(float3(0.17, 0.29, 0.32)), 0.48);
    float rim = saturate((0.12 - puddle) * 8.0) * step(0.005, puddle);
    pool += SurfaceColor(float3(0.35, 0.53, 0.49)) * rim * 0.08;
    return lerp(damp, pool, puddle * 0.82);
}

#endif
