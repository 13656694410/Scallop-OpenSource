using UnityEngine;

namespace Unity2DGems.PixelTreeWind
{
    /// <summary>
    /// Global wind state controller for 2D pixel-art trees, attached clusters, and windblown leaves.
    /// Scales breeze strength, downwind gust lean, and wind clock speed smoothly with weather/rain intensity.
    /// </summary>
    public static class PixelTreeWindGlobal
    {
        public const float CanopyPaddingPixels = 4f;

        public static readonly int WindGlobalId  = Shader.PropertyToID("_TreeWindGlobal");
        public static readonly int HeightPlaneId = Shader.PropertyToID("_TreeWindHeightPlane");
        public static readonly int UvBoundsId    = Shader.PropertyToID("_TreeWindUvBounds");
        public static readonly int WindRootId    = Shader.PropertyToID("_TreeWindRoot");
        public static readonly int WindClusterId = Shader.PropertyToID("_TreeWindCluster");
        public static readonly int NormalXSignId = Shader.PropertyToID("_NormalXSign");
        public static readonly int MacroNormalId = Shader.PropertyToID("_MacroBaseNormal");

        public static float CurrentWindTime { get; private set; }
        public static float CurrentRainIntensity { get; private set; }
        public static bool IsActive { get; private set; }

        /// <summary>Advances wind presentation time with rain acceleration (1.00x clear -> 1.35x full rain).</summary>
        public static float AdvanceWindTime(float currentTime, float deltaSeconds, float rainIntensity)
        {
            if (deltaSeconds <= 0f) return currentTime;
            float r = Mathf.Clamp01(rainIntensity);
            return currentTime + deltaSeconds * Mathf.Lerp(1.00f, 1.35f, r);
        }

        /// <summary>Pushes global wind uniforms to all shaders including PixelTreeWind.hlsl.</summary>
        public static void Apply(float windTime, float rainIntensity)
        {
            CurrentWindTime = windTime;
            CurrentRainIntensity = Mathf.Clamp01(rainIntensity);
            IsActive = true;

            float breeze = Mathf.Lerp(1.00f, 2.30f, CurrentRainIntensity);
            float gust   = Mathf.Lerp(0.45f, 1.40f, CurrentRainIntensity);
            Shader.SetGlobalVector(WindGlobalId, new Vector4(windTime, breeze, gust, 1f));
        }

        /// <summary>Zeros global wind uniforms (e.g., on scene unload or idle EditMode).</summary>
        public static void Reset()
        {
            CurrentWindTime = 0f;
            CurrentRainIntensity = 0f;
            IsActive = false;
            Shader.SetGlobalVector(WindGlobalId, Vector4.zero);
        }

        /// <summary>
        /// Evaluates the exact same local travelling gust envelope [0..1] as EvaluatePixelTreeWind() in HLSL.
        /// Used by WindblownLeaves2D so leaves detach specifically when a passing gust bends that crown.
        /// </summary>
        public static float EvaluateGustEnvelope(Vector2 rootXY, float windTime)
        {
            float spatial = rootXY.x * 0.25f + rootXY.y * 0.12f;
            return 0.5f + 0.5f * Mathf.Sin(windTime * 0.51f - spatial);
        }

        /// <summary>
        /// Exact CPU mirror of EvaluatePixelTreeWind() in PixelTreeWind.hlsl for deterministic verification
        /// or CPU-side gameplay/audio queries.
        /// </summary>
        public static float EvaluateWindPixelsCpu(
            Vector2 rootXY,
            float normH,
            float windTime,
            float rainIntensity,
            float windScale = 1f,
            float shakeStartTime = -100f,
            float shakeAmplitudePx = 0f)
        {
            float h = Mathf.Clamp01((normH - 0.25f) / 0.75f);
            if (h <= 0f) return 0f;

            float r = Mathf.Clamp01(rainIntensity);
            float breeze = Mathf.Lerp(1.00f, 2.30f, r);
            float gustStrength = Mathf.Lerp(0.45f, 1.40f, r);

            float spatial = rootXY.x * 0.25f + rootXY.y * 0.12f;
            float variation = Mathf.Sin(rootXY.x * 1.73f + rootXY.y * 2.39f);
            float gust = 0.5f + 0.5f * Mathf.Sin(windTime * 0.51f - spatial);
            float phase = windTime * 1.04f - spatial + 0.36f * variation - 0.32f * h;

            float sway = Mathf.Sin(phase) * breeze * Mathf.Lerp(0.38f, 0.91f, gust);
            float lean = gust * gust * gustStrength * 0.47f;

            float impulse = 0f;
            float impElapsed = windTime - shakeStartTime;
            if (impElapsed >= 0f && impElapsed < 0.65f && shakeAmplitudePx > 0.01f)
            {
                impulse = Mathf.Sin(impElapsed * 34.0f) * Mathf.Exp(-impElapsed * 7.5f) * shakeAmplitudePx;
            }

            return Mathf.Clamp(((sway + lean) * windScale + impulse) * h * h, -4.0f, 4.0f);
        }

        /// <summary>
        /// Computes atlas-safe UV bounds, exact single-pixel UV slope (carrying flipX sign),
        /// and object-space +/-4px horizontal quad padding for any Sprite or packed SpriteAtlas slice.
        /// </summary>
        public static void ComputeSpriteWindMetrics(
            Sprite sprite,
            bool flipX,
            out Vector4 uvBounds,
            out Vector2 signedPixelUv,
            out float padLocalX)
        {
            if (sprite == null || sprite.texture == null)
            {
                uvBounds = Vector4.zero;
                signedPixelUv = Vector2.zero;
                padLocalX = 0f;
                return;
            }

            float ppu = Mathf.Max(1f, sprite.pixelsPerUnit);
            padLocalX = CanopyPaddingPixels / ppu;

            Vector2[] uvs = sprite.uv;
            Vector2[] verts = sprite.vertices;
            float uMin, vMin, uMax, vMax;
            if (uvs != null && uvs.Length > 0)
            {
                uMin = uMax = uvs[0].x;
                vMin = vMax = uvs[0].y;
                for (int i = 1; i < uvs.Length; i++)
                {
                    Vector2 uv = uvs[i];
                    if (uv.x < uMin) uMin = uv.x;
                    if (uv.x > uMax) uMax = uv.x;
                    if (uv.y < vMin) vMin = uv.y;
                    if (uv.y > vMax) vMax = uv.y;
                }
            }
            else
            {
                Rect tr = sprite.textureRect;
                float invW = 1f / Mathf.Max(1, sprite.texture.width);
                float invH = 1f / Mathf.Max(1, sprite.texture.height);
                uMin = tr.xMin * invW;
                vMin = tr.yMin * invH;
                uMax = tr.xMax * invW;
                vMax = tr.yMax * invH;
            }

            float xSpan = 0f, ySpan = 0f;
            if (verts != null && verts.Length > 0)
            {
                float xMin = verts[0].x, xMax = verts[0].x;
                float yMin = verts[0].y, yMax = verts[0].y;
                for (int i = 1; i < verts.Length; i++)
                {
                    Vector2 v = verts[i];
                    if (v.x < xMin) xMin = v.x;
                    if (v.x > xMax) xMax = v.x;
                    if (v.y < yMin) yMin = v.y;
                    if (v.y > yMax) yMax = v.y;
                }
                xSpan = xMax - xMin;
                ySpan = yMax - yMin;
            }

            float uSpan = uMax - uMin;
            float vSpan = vMax - vMin;
            float onePixelUvX = (xSpan > 0.0001f && uSpan > 0.000001f)
                ? (uSpan / xSpan) * (1f / ppu)
                : (1f / Mathf.Max(1, sprite.texture.width));
            float onePixelUvY = (ySpan > 0.0001f && vSpan > 0.000001f)
                ? (vSpan / ySpan) * (1f / ppu)
                : (1f / Mathf.Max(1, sprite.texture.height));

            uvBounds = new Vector4(uMin, vMin, uMax, vMax);
            signedPixelUv = new Vector2(flipX ? -onePixelUvX : onePixelUvX, onePixelUvY);
        }
    }
}
