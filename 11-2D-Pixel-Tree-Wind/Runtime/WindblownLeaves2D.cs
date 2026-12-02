using UnityEngine;

namespace Unity2DGems.PixelTreeWind
{
    /// <summary>
    /// Zero-GC pooled drifting leaf emitter synchronized with PixelTreeWindGlobal's travelling gust wave.
    /// Releases single pixel leaves from visible PixelTreeWindCanopy crowns during passing gusts and
    /// dynamically tilts each leaf's tangent-space macro normal (_MacroBaseNormal & _NormalXSign) as it tumbles
    /// so OpenGL _NormalMap secondary textures catch directional sunlight and 2D point lamps.
    /// </summary>
    public sealed class WindblownLeaves2D : MonoBehaviour
    {
        [Tooltip("Target camera used to cull off-screen tree crowns. Defaults to Camera.main.")]
        public Camera TargetCamera;

        [Range(4, 64)]
        [Tooltip("Fixed leaf renderer pool size (zero runtime GC allocation after warm-up).")]
        public int Capacity = 24;

        [Tooltip("Fallback leaf sprite pool used if a PixelTreeWindCanopy does not specify its own LeafPalette.")]
        public Sprite[] DefaultLeafSprites;

        [Tooltip("Optional override material (defaults to the emitting tree's sharedMaterial).")]
        public Material LeafMaterialOverride;

        [Tooltip("Disable emission in winter or indoor scenes while allowing existing leaves to finish drifting.")]
        public bool EmissionEnabled = true;

        struct Leaf
        {
            public SpriteRenderer Renderer;
            public Vector3 Origin, Right, Up;
            public Color Tint;
            public float Age, Lifetime, Speed, Drop, Size, Phase;
        }

        Leaf[] _leaves;
        readonly System.Random _rng = new System.Random(93211);
        readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        float _emissionDelay;

        void Awake()
        {
            _leaves = new Leaf[Mathf.Max(4, Capacity)];
        }

        void Update()
        {
            if (_leaves == null) _leaves = new Leaf[Mathf.Max(4, Capacity)];
            var cam = TargetCamera != null ? TargetCamera : Camera.main;
            if (cam == null || !PixelTreeWindGlobal.IsActive) return;

            float dt = Mathf.Min(0.1f, Time.unscaledDeltaTime);
            Step(cam, PixelTreeWindGlobal.CurrentWindTime, dt, PixelTreeWindGlobal.CurrentRainIntensity, EmissionEnabled);
        }

        float Range(float min, float max) => Mathf.Lerp(min, max, (float)_rng.NextDouble());

        /// <summary>Deterministic simulation step usable from Update() or offline capture tools.</summary>
        public void Step(Camera cam, float windTime, float delta, float rainIntensity, bool allowEmission)
        {
            if (delta <= 0f || cam == null || _leaves == null) return;

            int free = -1;
            for (int i = 0; i < _leaves.Length; i++)
            {
                ref Leaf leaf = ref _leaves[i];
                if (leaf.Renderer != null && leaf.Renderer.enabled)
                {
                    leaf.Age += delta;
                    leaf.Renderer.enabled = leaf.Age < leaf.Lifetime;
                    if (leaf.Renderer.enabled) Pose(ref leaf);
                }
                if (free < 0 && (leaf.Renderer == null || !leaf.Renderer.enabled)) free = i;
            }

            _emissionDelay -= delta;
            if (_emissionDelay > 0f || free < 0 || !allowEmission) return;

            float rain = Mathf.Clamp01(rainIntensity);
            _emissionDelay = Range(0.25f, 0.43f) * Mathf.Lerp(1f, 0.68f, rain);

            var canopies = PixelTreeWindCanopy.AllActive;
            if (canopies.Count == 0) return;

            int start = _rng.Next(canopies.Count);
            float gustThreshold = Mathf.Lerp(0.65f, 0.50f, rain);

            for (int i = 0; i < canopies.Count; i++)
            {
                var tree = canopies[(start + i) % canopies.Count];
                if (tree == null || !tree.isActiveAndEnabled) continue;

                var sr = tree.Renderer;
                if (sr == null || sr.sprite == null) continue;
                if ((cam.cullingMask & (1 << sr.gameObject.layer)) == 0) continue;

                Vector3 rootPos = tree.transform.position;
                float height = tree.EffectiveHeightWorld;
                Vector3 crown = rootPos + sr.transform.up * (height * 0.76f);
                Vector3 vp = cam.WorldToViewportPoint(crown);
                if (vp.z <= 0f || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) continue;

                // Synchronized with PixelTreeWind.hlsl travelling gust envelope.
                float gust = PixelTreeWindGlobal.EvaluateGustEnvelope(rootPos, windTime);
                if (gust < gustThreshold) continue;

                var palette = (tree.LeafPalette != null && tree.LeafPalette.Length > 0)
                    ? tree.LeafPalette
                    : DefaultLeafSprites;
                if (palette == null || palette.Length == 0) continue;

                var sprite = palette[_rng.Next(palette.Length)];
                if (sprite == null) continue;

                Launch(ref _leaves[free], tree, crown, height, sprite, tree.LeafTint, rain);
                break;
            }
        }

        void Launch(ref Leaf leaf, PixelTreeWindCanopy tree, Vector3 crown, float height, Sprite sprite, Color tint, float rain)
        {
            var source = tree.Renderer;
            if (leaf.Renderer == null)
            {
                var go = new GameObject("DriftingLeaf");
                go.transform.SetParent(transform, false);
                leaf.Renderer = go.AddComponent<SpriteRenderer>();
            }

            var sr = leaf.Renderer;
            sr.gameObject.layer = source.gameObject.layer;
            sr.sprite = sprite;
            sr.sharedMaterial = LeafMaterialOverride != null ? LeafMaterialOverride : source.sharedMaterial;
            sr.sortingLayerID = source.sortingLayerID;
            sr.sortingOrder = source.sortingOrder + 2;
            sr.enabled = true;

            // Clear canopy UV-wind uniforms so drifting leaves do not inherit canopy shear.
            _mpb.Clear();
            _mpb.SetVector(PixelTreeWindGlobal.UvBoundsId, Vector4.zero);
            _mpb.SetVector(PixelTreeWindGlobal.WindClusterId, Vector4.zero);
            sr.SetPropertyBlock(_mpb);

            leaf.Right = source.transform.right;
            leaf.Up = source.transform.up;
            float scale = source.transform.TransformVector(Vector3.right).magnitude;
            leaf.Origin = crown
                + leaf.Right * (source.sprite.bounds.size.x * scale * Range(-0.15f, 0.20f))
                + leaf.Up * (height * Range(-0.10f, 0.10f));
            leaf.Age = 0f;
            leaf.Lifetime = Range(1.65f, 2.45f);
            leaf.Drop = height * Range(0.51f, 0.65f);
            leaf.Speed = scale * Range(0.70f, 1.12f) * Mathf.Lerp(1f, 1.60f, rain);
            leaf.Size = scale * Range(0.66f, 0.95f);
            leaf.Phase = Range(0f, 2f * Mathf.PI);
            leaf.Tint = tint;

            Pose(ref leaf);
        }

        void Pose(ref Leaf leaf)
        {
            float t = leaf.Age;
            float life = t / leaf.Lifetime;
            float flutter = leaf.Phase + 6f * t;

            float drift = leaf.Speed * (t + 0.09f * (Mathf.Sin(flutter) - Mathf.Sin(leaf.Phase)));
            float fall = leaf.Drop * (0.3f * life + 0.7f * life * life)
                       + leaf.Size * 0.10f * (Mathf.Cos(flutter) - Mathf.Cos(leaf.Phase));

            var tr = leaf.Renderer.transform;
            tr.position = leaf.Origin + leaf.Right * drift - leaf.Up * fall;

            float cosFlutter = Mathf.Cos(flutter);
            float tilt = Mathf.Atan2(leaf.Right.y, leaf.Right.x) * Mathf.Rad2Deg + 35f * Mathf.Sin(flutter);
            tr.rotation = Quaternion.Euler(0f, 0f, tilt);
            tr.localScale = new Vector3(leaf.Size, leaf.Size * (0.25f + 0.75f * Mathf.Abs(cosFlutter)), 1f);

            var color = leaf.Tint;
            color.a = Mathf.Clamp01((1f - life) * 4f);
            leaf.Renderer.color = color;

            // Tilt the leaf's tangent-space macro normal dynamically as it flutters in 3D space
            // so directional sun & 2D point lights shimmer realistically across the OpenGL _NormalMap.
            float pitch = Mathf.Sin(flutter) * 0.56f;
            float roll = Mathf.Cos(flutter * 0.7f) * 0.30f;
            Vector3 macroNormal = new Vector3(
                roll,
                pitch,
                Mathf.Sqrt(Mathf.Max(0.20f, 1f - roll * roll - pitch * pitch))
            ).normalized;

            leaf.Renderer.GetPropertyBlock(_mpb);
            _mpb.SetFloat(PixelTreeWindGlobal.NormalXSignId, cosFlutter >= 0f ? 1f : -1f);
            _mpb.SetVector(PixelTreeWindGlobal.MacroNormalId, new Vector4(macroNormal.x, macroNormal.y, macroNormal.z, 0f));
            leaf.Renderer.SetPropertyBlock(_mpb);
            _mpb.Clear();
        }
    }
}
