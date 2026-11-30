using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Unity2DGems.Weather2D
{
    /// <summary>
    /// Reusable zero-allocation dynamic Mesh quad builder.
    /// Packs hundreds of gradient rain streaks or segmented ripple rings into a single DrawCall.
    /// </summary>
    public sealed class DynamicQuadBatch2D : IDisposable
    {
        private readonly List<Vector3> _vertices = new List<Vector3>(4096);
        private readonly List<Color32> _colors = new List<Color32>(4096);
        private readonly List<int> _triangles = new List<int>(6144);

        public Mesh Mesh { get; }
        public MeshRenderer Renderer { get; }
        public int UploadCount { get; private set; }

        public DynamicQuadBatch2D(Transform parent, string name, Material sharedMaterial, int sortingOrder)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave, layer = parent.gameObject.layer };
            go.transform.SetParent(parent, worldPositionStays: false);

            Mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            Mesh.MarkDynamic();

            go.AddComponent<MeshFilter>().sharedMesh = Mesh;
            Renderer = go.AddComponent<MeshRenderer>();
            Renderer.sharedMaterial = sharedMaterial;
            Renderer.sortingOrder = sortingOrder;
            Renderer.shadowCastingMode = ShadowCastingMode.Off;
            Renderer.receiveShadows = false;
            Renderer.lightProbeUsage = LightProbeUsage.Off;
            Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Renderer.enabled = false;
        }

        public void Begin()
        {
            _vertices.Clear();
            _colors.Clear();
            _triangles.Clear();
        }

        public void AddQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            AddQuadGradient(a, b, c, d, color, color);
        }

        public void AddQuadGradient(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tailColor, Color headColor)
        {
            int start = _vertices.Count;
            _vertices.Add(a);
            _vertices.Add(b);
            _vertices.Add(c);
            _vertices.Add(d);

            Color32 tail = tailColor;
            Color32 head = headColor;
            _colors.Add(tail);
            _colors.Add(tail);
            _colors.Add(head);
            _colors.Add(head);

            _triangles.Add(start);
            _triangles.Add(start + 1);
            _triangles.Add(start + 2);
            _triangles.Add(start);
            _triangles.Add(start + 2);
            _triangles.Add(start + 3);
        }

        public void Upload(Bounds worldBounds)
        {
            if (_vertices.Count == 0)
            {
                Renderer.enabled = false;
                return;
            }

            Mesh.Clear();
            Mesh.SetVertices(_vertices);
            Mesh.SetColors(_colors);
            Mesh.SetTriangles(_triangles, 0, calculateBounds: false);
            Mesh.bounds = worldBounds;
            Renderer.enabled = true;
            UploadCount++;
        }

        public void Dispose()
        {
            if (Renderer != null)
            {
                Renderer.enabled = false;
                if (Application.isPlaying) UnityEngine.Object.Destroy(Renderer.gameObject);
                else UnityEngine.Object.DestroyImmediate(Renderer.gameObject);
            }
            if (Mesh != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(Mesh);
                else UnityEngine.Object.DestroyImmediate(Mesh);
            }
        }
    }

    /// <summary>
    /// Full-viewport 2D pixel rain curtain + dual-ring perspective water/ground ripples
    /// rendered in strictly 2 DrawCalls (1 batch for streaks, 1 batch for ground ripples).
    /// </summary>
    public sealed class TwoDrawCallRainSystem : IDisposable
    {
        private struct Drop
        {
            public Vector2 Position;
            public float Speed, Length, Width, Alpha;
            public bool Initialized;
        }

        private struct Ripple
        {
            public Vector2 Position;
            public float Age, Life, Radius;
            public bool OnWater, Active;
        }

        private const int MaxDrops = 360;
        private const int MaxRipples = 72;
        private const int RippleSegments = 12;

        private readonly GameObject _root;
        private readonly Material _ownedMaterial;
        private readonly DynamicQuadBatch2D _rainBatch;
        private readonly DynamicQuadBatch2D _rippleBatch;
        private readonly Drop[] _drops = new Drop[MaxDrops];
        private readonly Ripple[] _ripples = new Ripple[MaxRipples];
        private readonly Func<Vector2, bool> _isWaterOrPuddle;

        private float _spawnAccumulator;
        private int _dropGeneration;
        private uint _rippleSeq;

        [Range(0f, 1f)] public float Intensity { get; set; }
        public Vector2 WindDirection { get; set; } = new Vector2(0.32f, -1f);
        public int VisibleDropCount { get; private set; }
        public int VisibleRippleCount { get; private set; }

        public TwoDrawCallRainSystem(
            Transform parent = null,
            Material customUnlitVertexColorMaterial = null,
            Func<Vector2, bool> isWaterOrPuddleCallback = null,
            int rainSortingOrder = 30000,
            int rippleSortingOrder = 850)
        {
            _isWaterOrPuddle = isWaterOrPuddleCallback;
            _root = new GameObject("TwoDrawCallRain2D") { hideFlags = HideFlags.DontSave };
            if (parent != null) _root.transform.SetParent(parent, false);

            Material mat = customUnlitVertexColorMaterial;
            if (mat == null)
            {
                _ownedMaterial = new Material(Shader.Find("Sprites/Default"))
                {
                    name = "RainVertexColor_Runtime",
                    hideFlags = HideFlags.HideAndDontSave
                };
                mat = _ownedMaterial;
            }

            _rainBatch = new DynamicQuadBatch2D(_root.transform, "RainStreaks_Batch", mat, rainSortingOrder);
            _rippleBatch = new DynamicQuadBatch2D(_root.transform, "RainRipples_Batch", mat, rippleSortingOrder);
        }

        public void Tick(Camera orthoCamera, float deltaTime)
        {
            if (orthoCamera == null) return;
            float dt = Mathf.Max(0f, deltaTime);
            UpdateDrops(orthoCamera, dt);
            UpdateRipples(orthoCamera, dt);
        }

        private void UpdateDrops(Camera cam, float dt)
        {
            Bounds view = GetCameraBounds(cam, margin: 2f);
            int active = Intensity < 0.015f ? 0 : Mathf.Min(MaxDrops, Mathf.CeilToInt(MaxDrops * Intensity));
            _rainBatch.Begin();

            Vector2 dir = WindDirection.sqrMagnitude > 1e-4f ? WindDirection.normalized : Vector2.down;
            Vector2 perp = new Vector2(-dir.y, dir.x);

            for (int i = 0; i < active; i++)
            {
                Drop drop = _drops[i];
                if (!drop.Initialized)
                {
                    ResetDrop(i, view, anywhereInView: true);
                    drop = _drops[i];
                }

                drop.Position += WindDirection * (drop.Speed * dt);
                _drops[i].Position = drop.Position;

                if (drop.Position.y < view.min.y - 1f || drop.Position.x > view.max.x + 1f || drop.Position.x < view.min.x - 3f)
                {
                    _dropGeneration++;
                    ResetDrop(i, view, anywhereInView: false);
                    drop = _drops[i];
                }

                Vector2 half = dir * (drop.Length * 0.5f);
                Vector2 side = perp * (drop.Width * 0.5f);
                float headAlpha = Mathf.Clamp01(drop.Alpha * Mathf.Pow(Intensity, 0.85f));
                var tailCol = new Color(0.74f, 0.88f, 0.98f, headAlpha * 0.14f);
                var headCol = new Color(0.84f, 0.94f, 1f, headAlpha);

                _rainBatch.AddQuadGradient(
                    drop.Position - half - side,
                    drop.Position - half + side,
                    drop.Position + half + side,
                    drop.Position + half - side,
                    tailCol, headCol);
            }

            VisibleDropCount = active;
            _rainBatch.Upload(new Bounds(view.center, view.size + new Vector3(4f, 4f, 1f)));
        }

        private void ResetDrop(int index, Bounds view, bool anywhereInView)
        {
            float a = Hash01(index, _dropGeneration * 4 + 1);
            float b = Hash01(index, _dropGeneration * 4 + 2);
            float c = Hash01(index, _dropGeneration * 4 + 3);
            float d = Hash01(index, _dropGeneration * 4 + 4);

            float x = Mathf.Lerp(view.min.x - 2f, view.max.x, a);
            float y = anywhereInView ? Mathf.Lerp(view.min.y, view.max.y + 2f, b) : view.max.y + b * 3f;
            _drops[index] = new Drop
            {
                Position = new Vector2(x, y),
                Speed = 12f + c * 7.5f,
                Length = 0.42f + d * 0.48f,
                Width = 0.024f + c * 0.018f,
                Alpha = 0.56f + d * 0.34f,
                Initialized = true
            };
        }

        private void UpdateRipples(Camera cam, float dt)
        {
            Bounds view = GetCameraBounds(cam, margin: 1f);
            if (Intensity > 0.05f)
            {
                _spawnAccumulator += dt * (5f + 18f * Intensity);
                int budget = 0;
                while (_spawnAccumulator >= 1f && budget < 5)
                {
                    _spawnAccumulator -= 1f;
                    SpawnRipple(view);
                    budget++;
                }
                if (_spawnAccumulator > 5f) _spawnAccumulator = 5f;
            }
            else
            {
                _spawnAccumulator = 0f;
            }

            _rippleBatch.Begin();
            int visible = 0;
            for (int i = 0; i < _ripples.Length; i++)
            {
                Ripple r = _ripples[i];
                if (!r.Active) continue;
                if (Intensity <= 0.015f) { _ripples[i].Active = false; continue; }

                r.Age += dt;
                if (r.Age >= r.Life) { _ripples[i].Active = false; continue; }
                _ripples[i].Age = r.Age;

                float t = r.Age / r.Life;
                float radius = Mathf.Lerp(0.025f, r.Radius, t);
                float thickness = 0.022f + 0.024f * (1f - t);
                float fade = (1f - t) * (1f - 0.30f * t);
                float alpha = Mathf.Clamp01(fade * 0.84f * Intensity * (r.OnWater ? 1.12f : 1f));
                EmitEllipticRing(r.Position, radius, thickness, new Color(0.76f, 0.92f, 0.99f, alpha));

                if (t > 0.22f && t < 0.88f)
                {
                    float innerT = (t - 0.22f) / 0.66f;
                    float innerR = Mathf.Lerp(0.02f, r.Radius * 0.58f, innerT);
                    EmitEllipticRing(r.Position, innerR, thickness * 0.72f, new Color(0.80f, 0.94f, 1f, alpha * 0.52f * (1f - innerT * 0.5f)));
                }
                visible++;
            }

            VisibleRippleCount = visible;
            _rippleBatch.Upload(new Bounds(view.center, view.size + new Vector3(2f, 2f, 1f)));
        }

        private void SpawnRipple(Bounds view)
        {
            int slot = -1;
            for (int i = 0; i < _ripples.Length; i++)
            {
                if (!_ripples[i].Active) { slot = i; break; }
            }
            if (slot < 0) return;

            int seq = (int)(++_rippleSeq);
            Vector2 pos = new Vector2(
                Mathf.Lerp(view.min.x, view.max.x, Hash01(seq, 11)),
                Mathf.Lerp(view.min.y, view.max.y, Hash01(seq, 23)));
            bool water = _isWaterOrPuddle != null && _isWaterOrPuddle(pos);

            _ripples[slot] = new Ripple
            {
                Position = pos,
                Age = 0f,
                Life = (water ? 0.52f : 0.36f) + Hash01(seq, 37) * 0.22f,
                Radius = (water ? 0.24f : 0.14f) + Hash01(seq, 53) * 0.12f,
                OnWater = water,
                Active = true
            };
        }

        private void EmitEllipticRing(Vector2 center, float radius, float thickness, Color tint)
        {
            if (tint.a <= 0.02f) return;
            float outer = radius + thickness;
            for (int k = 0; k < RippleSegments; k++)
            {
                float a = k * Mathf.PI * 2f / RippleSegments;
                float b = (k + 1) * Mathf.PI * 2f / RippleSegments;
                Vector2 dirA = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.48f);
                Vector2 dirB = new Vector2(Mathf.Cos(b), Mathf.Sin(b) * 0.48f);
                _rippleBatch.AddQuad(center + dirA * radius, center + dirB * radius, center + dirB * outer, center + dirA * outer, tint);
            }
        }

        private static Bounds GetCameraBounds(Camera cam, float margin)
        {
            float halfH = cam.orthographicSize + margin;
            float halfW = cam.orthographicSize * cam.aspect + margin;
            Vector3 c = cam.transform.position;
            return new Bounds(new Vector3(c.x, c.y, 0f), new Vector3(halfW * 2f, halfH * 2f, 1f));
        }

        private static float Hash01(int a, int b)
        {
            unchecked
            {
                uint n = (uint)a * 747796405u + (uint)b * 2891336453u + 277803737u;
                n = ((n >> ((int)((n >> 28) + 4))) ^ n) * 277803737u;
                n ^= n >> 22;
                return (n & 0xFFFFFFu) / (float)0x1000000u;
            }
        }

        public void Dispose()
        {
            _rainBatch?.Dispose();
            _rippleBatch?.Dispose();
            if (_ownedMaterial != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_ownedMaterial);
                else UnityEngine.Object.DestroyImmediate(_ownedMaterial);
            }
            if (_root != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_root);
                else UnityEngine.Object.DestroyImmediate(_root);
            }
        }
    }
}
