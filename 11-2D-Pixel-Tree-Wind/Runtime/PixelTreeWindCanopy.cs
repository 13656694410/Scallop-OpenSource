using System.Collections.Generic;
using UnityEngine;

namespace Unity2DGems.PixelTreeWind
{
    /// <summary>
    /// Drop-in component for any 2D pixel-art tree SpriteRenderer using PixelTreeWind.hlsl.
    /// Uploads per-renderer MaterialPropertyBlock parameters once on enable/change with ZERO per-frame Update loop,
    /// supports synchronized attached clusters (fruits/ornaments), and provides one-shot GPU damped TriggerShake().
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class PixelTreeWindCanopy : MonoBehaviour
    {
        static readonly List<PixelTreeWindCanopy> ActiveCanopies = new List<PixelTreeWindCanopy>();
        public static IReadOnlyList<PixelTreeWindCanopy> AllActive => ActiveCanopies;

        [Tooltip("Height of the tree above its ground root pivot in local units. Set <= 0 to auto-derive from sprite bounds.")]
        [Min(0f)]
        public float VisualHeight = 0f;

        [Tooltip("Optional child SpriteRenderers (e.g. fruit clusters, hanging lanterns) that sway in lockstep with this canopy.")]
        public SpriteRenderer[] AttachedClusters;

        [Tooltip("Optional leaf sprite palette emitted by WindblownLeaves2D during passing gusts.")]
        public Sprite[] LeafPalette;

        [Tooltip("Optional tint applied to leaves released from this canopy.")]
        public Color LeafTint = Color.white;

        SpriteRenderer _renderer;
        MaterialPropertyBlock _mpb;
        float _padLocalX;
        float _shakeStartTime = -100f;
        float _shakeAmplitude;
        bool _initialized;

        public SpriteRenderer Renderer => _renderer != null ? _renderer : (_renderer = GetComponent<SpriteRenderer>());
        public float ShakeStartTime => _shakeStartTime;
        public float ShakeAmplitude => _shakeAmplitude;
        public float EffectiveHeightWorld => ResolveLocalHeight() * transform.TransformVector(Vector3.up).magnitude;

        void OnEnable()
        {
            if (!ActiveCanopies.Contains(this)) ActiveCanopies.Add(this);
            Synchronize();
        }

        void OnDisable()
        {
            ActiveCanopies.Remove(this);
            _initialized = false;
        }

        void OnValidate()
        {
            if (isActiveAndEnabled) Synchronize();
        }

        /// <summary>
        /// Computes and writes all wind uniforms to the canopy and any attached child clusters.
        /// Call after changing sprite, flipX, transform, or attached clusters at runtime.
        /// </summary>
        public void Synchronize()
        {
            var sr = Renderer;
            if (sr == null || sr.sprite == null) return;

            _initialized = true;
            PixelTreeWindGlobal.ComputeSpriteWindMetrics(
                sr.sprite,
                sr.flipX,
                out Vector4 uvBounds,
                out Vector2 signedPxUv,
                out _padLocalX);

            Vector3 rootPos = transform.position;
            Vector4 heightPlane = BuildHeightPlane(rootPos, transform.up, EffectiveHeightWorld);

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            sr.GetPropertyBlock(_mpb);
            _mpb.SetVector(PixelTreeWindGlobal.HeightPlaneId, heightPlane);
            _mpb.SetVector(PixelTreeWindGlobal.UvBoundsId, uvBounds);
            _mpb.SetVector(PixelTreeWindGlobal.WindRootId, new Vector4(rootPos.x, rootPos.y, signedPxUv.x, signedPxUv.y));
            _mpb.SetVector(PixelTreeWindGlobal.WindClusterId, new Vector4(0f, _padLocalX, _shakeStartTime, _shakeAmplitude));
            sr.SetPropertyBlock(_mpb);
            _mpb.Clear();

            SynchronizeAttachments(sr, rootPos, heightPlane);
        }

        /// <summary>
        /// Triggers a damped GPU impulse shake (e.g. fruit harvest, wood chopping, collision feedback).
        /// Writes MaterialPropertyBlock ONCE — the shader evaluates sin(dt*34) * exp(-dt*7.5) with zero per-frame CPU cost.
        /// </summary>
        public void TriggerShake(float amplitudePixels = 2.2f)
        {
            var sr = Renderer;
            if (sr == null) return;

            _shakeStartTime = PixelTreeWindGlobal.CurrentWindTime;
            _shakeAmplitude = Mathf.Max(0f, amplitudePixels);

            if (!_initialized)
            {
                Synchronize();
                return;
            }

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            sr.GetPropertyBlock(_mpb);
            _mpb.SetVector(PixelTreeWindGlobal.WindClusterId, new Vector4(0f, _padLocalX, _shakeStartTime, _shakeAmplitude));
            sr.SetPropertyBlock(_mpb);
            _mpb.Clear();

            Vector3 rootPos = transform.position;
            Vector4 heightPlane = BuildHeightPlane(rootPos, transform.up, EffectiveHeightWorld);
            SynchronizeAttachments(sr, rootPos, heightPlane);
        }

        void SynchronizeAttachments(SpriteRenderer canopyRenderer, Vector3 rootPos, Vector4 heightPlane)
        {
            if (AttachedClusters == null || AttachedClusters.Length == 0) return;

            float ppu = canopyRenderer.sprite != null && canopyRenderer.sprite.pixelsPerUnit > 0f
                ? canopyRenderer.sprite.pixelsPerUnit
                : 16f;
            float scaleX = transform.TransformVector(Vector3.right).magnitude;
            float worldUnitPerPx = scaleX / ppu;
            float maxLocalH = Mathf.Max(0.35f, ResolveLocalHeight());

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            for (int i = 0; i < AttachedClusters.Length; i++)
            {
                var child = AttachedClusters[i];
                if (child == null) continue;

                float localY = transform.InverseTransformPoint(child.transform.position).y;
                float normH = Mathf.Clamp01(localY / maxLocalH);

                child.GetPropertyBlock(_mpb);
                _mpb.SetVector(PixelTreeWindGlobal.HeightPlaneId, heightPlane);
                _mpb.SetVector(PixelTreeWindGlobal.UvBoundsId, Vector4.zero);
                _mpb.SetVector(PixelTreeWindGlobal.WindRootId, new Vector4(rootPos.x, rootPos.y, worldUnitPerPx, 0f));
                _mpb.SetVector(PixelTreeWindGlobal.WindClusterId, new Vector4(1f, normH, _shakeStartTime, _shakeAmplitude));
                child.SetPropertyBlock(_mpb);
                _mpb.Clear();
            }
        }

        float ResolveLocalHeight()
        {
            if (VisualHeight > 0.01f) return VisualHeight;
            var sp = Renderer != null ? Renderer.sprite : null;
            if (sp == null) return 3f;
            return Mathf.Max(0.35f, (sp.rect.height - sp.pivot.y) / Mathf.Max(1f, sp.pixelsPerUnit));
        }

        public static Vector4 BuildHeightPlane(Vector2 rootXY, Vector2 upAxis, float visualHeightWorld)
        {
            Vector2 up = upAxis.sqrMagnitude > 1e-6f ? upAxis.normalized : Vector2.up;
            return new Vector4(up.x, up.y, -Vector2.Dot(rootXY, up), Mathf.Max(0.35f, visualHeightWorld));
        }
    }
}
