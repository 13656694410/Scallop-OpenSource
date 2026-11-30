using System;
using UnityEngine;

namespace Unity2DGems.Lighting2D
{
    /// <summary>
    /// Pure value struct describing active celestial shadow direction, length multiplier, and intensity.
    /// Includes a smooth dual-track (Daytime Sun + Nighttime Moon) solver with zero horizon pop.
    /// </summary>
    [Serializable]
    public struct CelestialShadowState
    {
        public bool IsActive;
        public bool IsMoonTrack;
        public Vector2 ShadowDirection;
        public float ShadowLengthScale;
        public float Intensity;

        /// <summary>
        /// Evaluates dual-track sun (06:00..18:30) and moon (19:00..05:30) trajectories from a 24-hour clock.
        /// Smoothly fades out at dawn/dusk transitions so shadow orientation never snaps across the screen.
        /// </summary>
        public static CelestialShadowState EvaluateDualTrack(float hour24)
        {
            float h = ((hour24 % 24f) + 24f) % 24f;

            // Daytime Sun Track: 06:00 -> 18:30 (Sun moves East -> South -> West; shadow sweeps West -> North -> East)
            if (h >= 6f && h <= 18.5f)
            {
                float u = (h - 6f) / 12.5f; // 0..1
                float azimuth = Mathf.Lerp(-72f, 72f, u) * Mathf.Deg2Rad;
                float elevation = Mathf.Sin(u * Mathf.PI); // 0 at horizon, 1 at solar noon
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.Min(u * 5.5f, (1f - u) * 5.5f));

                return new CelestialShadowState
                {
                    IsActive = fade > 0.005f,
                    IsMoonTrack = false,
                    ShadowDirection = new Vector2(Mathf.Sin(azimuth), Mathf.Lerp(0.32f, 0.85f, 1f - elevation)).normalized,
                    ShadowLengthScale = Mathf.Lerp(1.65f, 0.48f, elevation),
                    Intensity = fade
                };
            }

            // Nighttime Moon Track: 19:00 -> 05:30 (Softer, cooler lunar arc)
            float nightH = h >= 19f ? h - 19f : h + 5f; // 0..10.5 duration
            if (nightH >= 0f && nightH <= 10.5f)
            {
                float u = nightH / 10.5f;
                float azimuth = Mathf.Lerp(-48f, 48f, u) * Mathf.Deg2Rad;
                float elevation = Mathf.Sin(u * Mathf.PI);
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.Min(u * 4.5f, (1f - u) * 4.5f));

                return new CelestialShadowState
                {
                    IsActive = fade > 0.005f,
                    IsMoonTrack = true,
                    ShadowDirection = new Vector2(Mathf.Sin(azimuth), Mathf.Lerp(0.40f, 0.78f, 1f - elevation)).normalized,
                    ShadowLengthScale = Mathf.Lerp(1.25f, 0.62f, elevation),
                    Intensity = fade * 0.52f
                };
            }

            // Civil twilight crossfade gap (05:30..06:00 & 18:30..19:00): contact shadow remains, long shadow rests at 0 alpha
            return new CelestialShadowState
            {
                IsActive = false,
                ShadowDirection = Vector2.up,
                ShadowLengthScale = 1f,
                Intensity = 0f
            };
        }
    }

    /// <summary>
    /// Lightweight unlit ground shadow & ambient contact shadow projector.
    /// Decoupled from URP ShadowCaster2D so hundreds of trees, characters, and props render in a single instanced/batched pass.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class DualTrackShadow2D : MonoBehaviour
    {
        public Transform Caster;
        public SpriteRenderer LongShadowRenderer;
        public SpriteRenderer ContactShadowRenderer;

        [Min(0.01f)] public float CasterHeight = 2f;
        [Min(0.01f)] public float CasterWidth = 2f;
        public float FootYOffset = -1f;

        [Range(0f, 1f)] public float BaseLongAlpha = 0.24f;
        [Range(0f, 1f)] public float BaseContactAlpha = 0.22f;
        public bool CastLongShadow = true;
        public bool KeepContactShadowAtTwilight = true;

        private static readonly Color DayShadowTint = new Color(0.025f, 0.035f, 0.085f, 1f);
        private static readonly Color MoonShadowTint = new Color(0.020f, 0.045f, 0.110f, 1f);

        private CelestialShadowState _state;
        private bool _hasState;

        public void Apply(CelestialShadowState state)
        {
            _state = state;
            _hasState = true;
            UpdateProjection();
        }

        private void LateUpdate()
        {
            if (_hasState) UpdateProjection();
        }

        private void UpdateProjection()
        {
            Transform root = Caster != null ? Caster : transform;
            Vector3 feet = root.position + Vector3.up * FootYOffset;
            Color tint = _state.IsMoonTrack ? MoonShadowTint : DayShadowTint;

            if (LongShadowRenderer != null)
            {
                LongShadowRenderer.enabled = CastLongShadow && _state.IsActive && _state.Intensity > 0.01f;
                if (LongShadowRenderer.enabled)
                {
                    Vector2 dir = _state.ShadowDirection.sqrMagnitude > 0.001f ? _state.ShadowDirection.normalized : Vector2.up;
                    float length = Mathf.Max(0.05f, CasterHeight * _state.ShadowLengthScale);
                    LongShadowRenderer.transform.position = feet + (Vector3)(dir * (length * 0.5f));
                    LongShadowRenderer.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
                    SetWorldSize(LongShadowRenderer, new Vector2(CasterWidth, length));
                    LongShadowRenderer.color = new Color(tint.r, tint.g, tint.b, BaseLongAlpha * _state.Intensity);
                }
            }

            if (ContactShadowRenderer != null)
            {
                float weight = KeepContactShadowAtTwilight ? Mathf.Lerp(0.6f, 1f, _state.Intensity) : _state.Intensity;
                float alpha = BaseContactAlpha * weight;
                ContactShadowRenderer.enabled = alpha > 0.001f;
                ContactShadowRenderer.transform.position = feet;
                ContactShadowRenderer.transform.rotation = Quaternion.identity;
                SetWorldSize(ContactShadowRenderer, new Vector2(CasterWidth * 0.9f, CasterWidth * 0.3f));
                ContactShadowRenderer.color = new Color(tint.r, tint.g, tint.b, alpha);
            }
        }

        private static void SetWorldSize(SpriteRenderer renderer, Vector2 targetWorldSize)
        {
            Vector3 spriteBounds = renderer.sprite != null ? renderer.sprite.bounds.size : Vector3.one;
            Vector3 parentScale = renderer.transform.parent != null ? renderer.transform.parent.lossyScale : Vector3.one;
            renderer.transform.localScale = new Vector3(
                Mathf.Max(0.01f, targetWorldSize.x) / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x) * spriteBounds.x),
                Mathf.Max(0.01f, targetWorldSize.y) / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y) * spriteBounds.y),
                1f);
        }
    }
}
