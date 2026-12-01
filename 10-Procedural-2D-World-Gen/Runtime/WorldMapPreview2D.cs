#if UNITY_5_3_OR_NEWER
using UnityEngine;

namespace Unity2DGems.ProceduralWorldGen
{
    /// <summary>
    /// Optional zero-setup Unity preview component.
    /// Attach to any GameObject with a SpriteRenderer (auto-added if missing) to preview all 3 presets,
    /// inspect Sea/River/Lake zero-save classification, and benchmark generation time in Play or Edit mode.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class WorldMapPreview2D : MonoBehaviour
    {
        [Header("World Generation Settings")]
        public WorldRegionPreset Region = WorldRegionPreset.EasternCoast;
        public int Seed = 20261201;
        [Range(96, 512)] public int Width = 384;
        [Range(64, 512)] public int Height = 256;
        public bool GenerateRoad = true;
        public bool GeneratePlateaus = true;
        public bool BlocksShore = true;

        [Header("Visualization")]
        public bool ShowWaterBodyClassification = true;
        public bool RegenerateOnStart = true;

        [Header("Last Run Telemetry (Read-Only)")]
        [SerializeField] string _lastFingerprint;
        [SerializeField] float _lastElapsedMs;
        [SerializeField] int _lastWalkableCount;
        [SerializeField] int _lastReachableCount;

        Texture2D _previewTex;
        Sprite _previewSprite;

        public ProceduralWorldMap LastMap { get; private set; }

        void Start()
        {
            if (RegenerateOnStart) Regenerate();
        }

        void OnDestroy()
        {
            ReleaseResources();
        }

        [ContextMenu("Regenerate Preview Now")]
        public void Regenerate()
        {
            WorldGenSettings settings;
            if (Region == WorldRegionPreset.FrontierIsland)
            {
                settings = WorldGenSettings.FrontierPreset(Seed, Width, Height);
            }
            else if (Region == WorldRegionPreset.EasternCoast)
            {
                settings = new WorldGenSettings(
                    width: Width, height: Height, seed: Seed,
                    region: WorldRegionPreset.EasternCoast,
                    waterPercent: 22, flowerPercent: 1, dirtPercent: 12,
                    patchScale: 8, spawnRadius: 4, roadWidth: 8, starterPlotSize: 10,
                    generateRoad: GenerateRoad, generatePlateaus: GeneratePlateaus, blocksShore: BlocksShore);
            }
            else
            {
                settings = new WorldGenSettings(
                    width: Width, height: Height, seed: Seed,
                    region: WorldRegionPreset.MirrorLake,
                    waterPercent: 20, flowerPercent: 0, dirtPercent: 4,
                    patchScale: 8, spawnRadius: 4, roadWidth: 8, starterPlotSize: 10,
                    generateRoad: GenerateRoad, generatePlateaus: GeneratePlateaus, blocksShore: BlocksShore);
            }

            WorldGenerationReport report = ProceduralWorldPipeline.GenerateWithReport(settings);
            LastMap = report.Map;
            _lastFingerprint = report.Fingerprint;
            _lastElapsedMs = (float)report.ElapsedMilliseconds;
            _lastWalkableCount = report.Validation.WalkableCount;
            _lastReachableCount = report.Validation.ReachableCount;

            BakeTexture(report.Map);
        }

        void BakeTexture(ProceduralWorldMap map)
        {
            if (_previewTex == null || _previewTex.width != map.Width || _previewTex.height != map.Height)
            {
                ReleaseResources();
                _previewTex = new Texture2D(map.Width, map.Height, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    name = "ProceduralWorldPreviewTex"
                };
                _previewSprite = Sprite.Create(
                    _previewTex,
                    new Rect(0, 0, map.Width, map.Height),
                    new Vector2(0.5f, 0.5f),
                    16f);
                GetComponent<SpriteRenderer>().sprite = _previewSprite;
            }

            var pixels = new Color32[map.CellCount];
            for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                int idx = y * map.Width + x;
                Color32 c = ResolveColor(map, x, y);
                pixels[idx] = c;
            }

            // Highlight spawn marker in warm gold
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int sx = map.SpawnX + dx;
                int sy = map.SpawnY + dy;
                if (map.InBounds(sx, sy))
                    pixels[sy * map.Width + sx] = new Color32(255, 224, 96, 255);
            }

            _previewTex.SetPixels32(pixels);
            _previewTex.Apply(false, false);
        }

        Color32 ResolveColor(ProceduralWorldMap map, int x, int y)
        {
            if (map.HasBridge(x, y)) return new Color32(232, 166, 82, 255);
            if (map.HasRoad(x, y)) return new Color32(68, 76, 92, 255);
            if (map.IsCliffFace(x, y)) return new Color32(68, 58, 66, 255);
            if (map.ElevationAt(x, y) > 0) return new Color32(124, 192, 108, 255);

            TerrainType t = map.At(x, y);
            if (t == TerrainType.Water)
            {
                if (!ShowWaterBodyClassification) return new Color32(36, 98, 152, 255);
                switch (map.WaterKindAt(x, y))
                {
                    case WaterBodyKind.Sea: return new Color32(24, 72, 128, 255);
                    case WaterBodyKind.River: return new Color32(42, 148, 196, 255);
                    default: return new Color32(38, 174, 156, 255);
                }
            }

            switch (t)
            {
                case TerrainType.Dirt: return new Color32(168, 122, 74, 255);
                case TerrainType.Flower: return new Color32(148, 196, 104, 255);
                case TerrainType.Sand: return new Color32(238, 212, 142, 255);
                default: return new Color32(82, 150, 82, 255);
            }
        }

        void ReleaseResources()
        {
            if (_previewSprite != null)
            {
                Destroy(_previewSprite);
                _previewSprite = null;
            }
            if (_previewTex != null)
            {
                Destroy(_previewTex);
                _previewTex = null;
            }
        }
    }
}
#endif
