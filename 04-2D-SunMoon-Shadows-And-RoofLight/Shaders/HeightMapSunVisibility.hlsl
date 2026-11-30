#ifndef UNITY2DGEMS_HEIGHTMAP_SUN_VISIBILITY_HLSL
#define UNITY2DGEMS_HEIGHTMAP_SUN_VISIBILITY_HLSL

TEXTURE2D(_StructureHeightShadowMap);
SAMPLER(sampler_StructureHeightShadowMap);

float4 _StructureShadowBounds;     // xy = world min, zw = 1 / world extent
float4 _StructureShadowSun;        // xy = ground shadow offset per unit height, z = depth bias, w = shadow strength
float4 _StructureHeightAxis;       // xy = 2.5D vertical projection axis, zw = shadow map texel dimensions
float4 _StructureReceiverPlane;    // affine receiver height: dot(worldXY, xy) + z; w = max receiver height

half SampleHeightMapSunVisibility(float3 worldPos, float2 receiverOffset = float2(0.0, 0.0))
{
    if (_StructureShadowSun.w <= 0.0) return 1.0h;

    float height = clamp(
        dot(worldPos.xy, _StructureReceiverPlane.xy) + _StructureReceiverPlane.z,
        0.0,
        max(0.0, _StructureReceiverPlane.w));

    float2 projected = worldPos.xy + (_StructureShadowSun.xy - _StructureHeightAxis.xy) * height + receiverOffset;
    float2 uv = (projected - _StructureShadowBounds.xy) * _StructureShadowBounds.zw;
    if (any(uv < 0.0) || any(uv > 1.0)) return 1.0h;

    float bias = height <= 0.001 ? min(_StructureShadowSun.z, 0.001) : _StructureShadowSun.z;
    float threshold = height + max(0.0001, bias);

    half occluded;
    if (_StructureHeightAxis.z > 1.5 && _StructureHeightAxis.w > 1.5)
    {
        // 4-tap percentage-closer bilinear filtering for crisp yet alias-free 2.5D roof shadow edges
        float2 texSize = _StructureHeightAxis.zw;
        float2 invTexSize = 1.0 / texSize;
        float2 coord = uv * texSize - 0.5;
        float2 baseTexel = floor(coord);
        float2 fracPart = coord - baseTexel;
        float2 uv00 = (baseTexel + 0.5) * invTexSize;

        half s00 = step(threshold, SAMPLE_TEXTURE2D(_StructureHeightShadowMap, sampler_StructureHeightShadowMap, uv00).r);
        half s10 = step(threshold, SAMPLE_TEXTURE2D(_StructureHeightShadowMap, sampler_StructureHeightShadowMap, uv00 + float2(invTexSize.x, 0.0)).r);
        half s01 = step(threshold, SAMPLE_TEXTURE2D(_StructureHeightShadowMap, sampler_StructureHeightShadowMap, uv00 + float2(0.0, invTexSize.y)).r);
        half s11 = step(threshold, SAMPLE_TEXTURE2D(_StructureHeightShadowMap, sampler_StructureHeightShadowMap, uv00 + invTexSize).r);

        occluded = lerp(lerp(s00, s10, (half)fracPart.x), lerp(s01, s11, (half)fracPart.x), (half)fracPart.y);
    }
    else
    {
        float blocker = SAMPLE_TEXTURE2D(_StructureHeightShadowMap, sampler_StructureHeightShadowMap, uv).r;
        occluded = step(threshold, blocker);
    }

    return 1.0h - occluded * (half)_StructureShadowSun.w;
}

#endif
