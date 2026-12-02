#ifndef UNITY2DGEMS_PIXEL_TREE_WIND_INCLUDED
#define UNITY2DGEMS_PIXEL_TREE_WIND_INCLUDED

// Global wind uniforms driven by PixelTreeWindGlobal.Apply():
//   x = windTime (seconds, accelerated in heavy rain)
//   y = breezeStrength (clear ~1.00, full rain ~2.30)
//   z = gustStrength   (clear ~0.45, full rain ~1.40)
//   w = enabled        (0 = disabled / EditMode still, 1 = active)
float4 _TreeWindGlobal;

// Per-material / per-renderer parameters (set via MaterialPropertyBlock):
half _TreeWindScale;
float4 _TreeWindUvBounds;    // (uMin, vMin, uMax, vMax) in _MainTex / SpriteAtlas; z <= x disables canopy UV wind
float4 _TreeWindRoot;        // Canopy: (rootX, rootY, signedOnePixelUvX, onePixelUvY); Attachment: (rootX, rootY, worldUnitsPerPixel, 0)
float4 _TreeWindCluster;     // (isAttachment 0/1, padLocalX_or_attachmentNormH, shakeStartTime, shakeAmplitudePx)
float4 _TreeWindHeightPlane; // (upX, upY, -dot(rootXY, up), visualHeightWorld)

/// Evaluates continuous horizontal pixel displacement in [-4, +4] source-art pixels.
/// Shared by both the canopy fragment shader and attached fruit/ornament vertex offset.
float EvaluatePixelTreeWind(float2 rootXY, float normH)
{
    // 1. Anchor bottom 25% (roots & lower trunk) strictly at 0 displacement.
    float h = saturate((normH - 0.25) / 0.75);
    if (h <= 0.0) return 0.0;

    // 2. Travelling world-space gust wave + deterministic per-tree variation + continuous crown lag.
    float t = _TreeWindGlobal.x;
    float spatial = dot(rootXY, float2(0.25, 0.12));
    float variation = sin(dot(rootXY, float2(1.73, 2.39)));
    float gust = 0.5 + 0.5 * sin(t * 0.51 - spatial);
    float phase = t * 1.04 - spatial + 0.36 * variation - 0.32 * h;

    float sway = sin(phase) * _TreeWindGlobal.y * lerp(0.38, 0.91, gust);
    float lean = gust * gust * _TreeWindGlobal.z * 0.47;

    // 3. One-shot GPU damped impulse (harvest / impact shake) with zero per-frame CPU loop.
    float impulse = 0.0;
    float impElapsed = t - _TreeWindCluster.z;
    if (impElapsed >= 0.0 && impElapsed < 0.65 && _TreeWindCluster.w > 0.01)
    {
        impulse = sin(impElapsed * 34.0) * exp(-impElapsed * 7.5) * _TreeWindCluster.w;
    }

    // 4. Quadratic cantilever bend (h^2): 0% at trunk base, ~11% mid-height, 100% at crown tip.
    return clamp(((sway + lean) * _TreeWindScale + impulse) * h * h, -4.0, 4.0);
}

/// Expands the horizontal sprite quad by +/-4 source-art pixels in object space with exact du/dx UV
/// extrapolation so swaying crowns never clip flat against tight sprite mesh borders.
void TreeWindExpandCanopyVertex(inout float3 positionOS, inout float2 uv)
{
    if (_TreeWindGlobal.w < 0.5 || _TreeWindScale <= 0.001) return;
    if (_TreeWindCluster.x >= 0.5) return;
    if (_TreeWindUvBounds.z <= _TreeWindUvBounds.x) return;

    float padLocalX = _TreeWindCluster.y;
    float absPxUvX = abs(_TreeWindRoot.z);
    if (padLocalX <= 0.0 || absPxUvX <= 0.0) return;

    float uMid = 0.5 * (_TreeWindUvBounds.x + _TreeWindUvBounds.z);
    float side = uv.x < uMid ? -1.0 : 1.0;
    positionOS.x += side * padLocalX;
    uv.x += side * (4.0 * absPxUvX);
}

/// Offsets attached child sprites (fruit clusters, hanging lanterns, blossoms) in world space
/// by evaluating the exact same EvaluatePixelTreeWind() at the attachment's normalized height.
void TreeWindOffsetAttachmentWorld(inout float3 positionWS, float4 heightPlane)
{
    if (_TreeWindGlobal.w < 0.5 || _TreeWindScale <= 0.001) return;
    if (_TreeWindCluster.x < 0.5) return;

    float worldUnitPerPx = _TreeWindRoot.z;
    if (worldUnitPerPx <= 0.0) return;

    float normH = _TreeWindCluster.y;
    float shiftPx = EvaluatePixelTreeWind(_TreeWindRoot.xy, normH);

    float2 upAxis = heightPlane.xy;
    float upLen = length(upAxis);
    upAxis = upLen > 0.0001 ? (upAxis / upLen) : float2(0.0, 1.0);
    float2 rightAxis = float2(upAxis.y, -upAxis.x);

    positionWS.xy += rightAxis * (shiftPx * worldUnitPerPx);
}

/// Continuously offsets horizontal texture UV for point-filtered pixel art while keeping vertical UV
/// strictly fixed (zero vertical crown bobbing). Returns false when shifted outside sprite atlas bounds.
bool TreeWindSampleUv(float3 positionWS, float4 heightPlane, inout float2 uv)
{
    if (_TreeWindGlobal.w < 0.5 || _TreeWindScale <= 0.001) return true;
    if (_TreeWindCluster.x >= 0.5) return true;
    if (_TreeWindUvBounds.z <= _TreeWindUvBounds.x) return true;

    float maxH = max(0.35, heightPlane.w);
    float heightWS = max(0.0, dot(positionWS.xy, heightPlane.xy) + heightPlane.z);
    float normH = saturate(heightWS / maxH);

    float shiftPx = EvaluatePixelTreeWind(_TreeWindRoot.xy, normH);

    // _TreeWindRoot.z encodes both one-pixel UV step and flipX sign.
    uv.x -= shiftPx * _TreeWindRoot.z;

    if (uv.x < _TreeWindUvBounds.x || uv.x > _TreeWindUvBounds.z ||
        uv.y < _TreeWindUvBounds.y || uv.y > _TreeWindUvBounds.w)
    {
        return false;
    }
    return true;
}

#endif
