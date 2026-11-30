using System;
using System.Collections.Generic;
using Unity2DGems.Common;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Unity2DGems.DualGrid
{
    [Serializable]
    public sealed class DualGridLayerBinding
    {
        public SurfaceKind Surface = SurfaceKind.Grass;

        [Tooltip("Slot 0 stays null. Slots 1..15 map corner bitmasks: SW=1, SE=2, NW=4, NE=8.")]
        public TileBase[] MaskTiles = new TileBase[16];
    }

    [CreateAssetMenu(menuName = "Unity2D Gems/Dual Grid Palette", fileName = "DualGridPalette2D")]
    public sealed class DualGridPalette2D : ScriptableObject
    {
        public DualGridLayerBinding[] Layers = Array.Empty<DualGridLayerBinding>();

        public bool TryValidate(out string error)
        {
            error = null;
            var seen = new HashSet<SurfaceKind>();
            foreach (var layer in Layers ?? Array.Empty<DualGridLayerBinding>())
            {
                if (layer == null) { error = "Null layer binding in DualGridPalette2D."; return false; }
                if (!seen.Add(layer.Surface)) { error = $"Duplicate surface layer: {layer.Surface}"; return false; }
                if (layer.MaskTiles == null || layer.MaskTiles.Length != 16)
                {
                    error = $"Layer {layer.Surface} must define exactly 16 mask slots.";
                    return false;
                }
                if (layer.MaskTiles[0] != null)
                {
                    error = $"Layer {layer.Surface} slot 0 (mask 0000) must remain null.";
                    return false;
                }
                for (int i = 1; i < 16; i++)
                {
                    if (layer.MaskTiles[i] == null)
                    {
                        error = $"Layer {layer.Surface} is missing tile for bitmask {i}.";
                        return false;
                    }
                }
            }
            return true;
        }
    }

    /// <summary>
    /// Straddles logical cells by shifting display Tilemaps by (-0.5, -0.5) in world-cell basis.
    /// Every display cell (x, y) inspects the 4 logical cells around its corner:
    /// SW=(x-1,y-1), SE=(x,y-1), NW=(x-1,y), NE=(x,y) -> 4-bit mask in [0..15].
    /// </summary>
    public sealed class DualGridTilemapSync : IDisposable
    {
        private readonly List<Tilemap> _outputs = new List<Tilemap>();
        private readonly List<TileBase[]> _maskTables = new List<TileBase[]>();
        private readonly List<SurfaceKind> _surfaces = new List<SurfaceKind>();
        private readonly List<TileBase[]> _lastWritten = new List<TileBase[]>();

        private IGrid2D _grid;
        private bool[] _dirtyCorners;
        private readonly List<int> _pendingCorners = new List<int>();

        public IReadOnlyList<Tilemap> OutputTilemaps => _outputs;
        public int LastCornerRefreshCount { get; private set; }
        public int LastTileWriteCount { get; private set; }

        public void Initialize(IGrid2D grid, Tilemap referenceLogicalTilemap, DualGridPalette2D palette, int baseSortingOrder = -10)
        {
            Dispose();
            _grid = grid ?? throw new ArgumentNullException(nameof(grid));
            if (referenceLogicalTilemap == null) throw new ArgumentNullException(nameof(referenceLogicalTilemap));
            if (palette == null) throw new ArgumentNullException(nameof(palette));

            int cornerCount = checked((grid.Width + 1) * (grid.Height + 1));
            _dirtyCorners = new bool[cornerCount];

            Vector3 originCenter = referenceLogicalTilemap.GetCellCenterWorld(Vector3Int.zero);
            Vector3 dx = referenceLogicalTilemap.GetCellCenterWorld(Vector3Int.right) - originCenter;
            Vector3 dy = referenceLogicalTilemap.GetCellCenterWorld(Vector3Int.up) - originCenter;
            var refRenderer = referenceLogicalTilemap.GetComponent<TilemapRenderer>();

            for (int i = 0; i < palette.Layers.Length; i++)
            {
                var binding = palette.Layers[i];
                var go = new GameObject($"DualGrid_{binding.Surface}", typeof(Tilemap), typeof(TilemapRenderer))
                {
                    hideFlags = HideFlags.DontSave
                };
                go.transform.SetParent(referenceLogicalTilemap.transform, worldPositionStays: false);

                var map = go.GetComponent<Tilemap>();
                map.tileAnchor = new Vector3(0.5f, 0.5f, 0f);

                // Shift by -0.5 cell along world basis vectors (supports scaled/rotated parent grids).
                Vector3 childCenter = map.GetCellCenterWorld(Vector3Int.zero);
                go.transform.position += originCenter - 0.5f * (dx + dy) - childCenter;

                var renderer = go.GetComponent<TilemapRenderer>();
                if (refRenderer != null)
                {
                    renderer.sortingLayerID = refRenderer.sortingLayerID;
                    renderer.sharedMaterial = refRenderer.sharedMaterial;
                }
                renderer.sortingOrder = baseSortingOrder + i;

                _outputs.Add(map);
                _maskTables.Add(binding.MaskTiles);
                _surfaces.Add(binding.Surface);
                _lastWritten.Add(new TileBase[cornerCount]);
            }

            MarkAllDirty();
            FlushDirtyCorners();
        }

        public void MarkLogicalRectDirty(int x0, int y0, int x1, int y1)
        {
            if (_grid == null || _dirtyCorners == null) return;
            int stride = _grid.Width + 1;
            int cx0 = Mathf.Clamp(x0, 0, _grid.Width - 1);
            int cy0 = Mathf.Clamp(y0, 0, _grid.Height - 1);
            int cx1 = Mathf.Clamp(x1, 0, _grid.Width);
            int cy1 = Mathf.Clamp(y1, 0, _grid.Height);

            for (int y = cy0; y < cy1; y++)
            {
                for (int x = cx0; x < cx1; x++)
                {
                    int d = y * stride + x;
                    EnqueueCorner(d);
                    EnqueueCorner(d + 1);
                    EnqueueCorner(d + stride);
                    EnqueueCorner(d + stride + 1);
                }
            }
        }

        public void MarkAllDirty()
        {
            if (_dirtyCorners == null) return;
            for (int i = 0; i < _dirtyCorners.Length; i++)
                EnqueueCorner(i);
        }

        public void FlushDirtyCorners()
        {
            LastCornerRefreshCount = 0;
            LastTileWriteCount = 0;
            if (_grid == null || _pendingCorners.Count == 0) return;

            int stride = _grid.Width + 1;
            foreach (int cornerIdx in _pendingCorners)
            {
                _dirtyCorners[cornerIdx] = false;
                LastCornerRefreshCount++;

                int cx = cornerIdx % stride;
                int cy = cornerIdx / stride;

                SurfaceKind sw = SampleClamped(cx - 1, cy - 1);
                SurfaceKind se = SampleClamped(cx, cy - 1);
                SurfaceKind nw = SampleClamped(cx - 1, cy);
                SurfaceKind ne = SampleClamped(cx, cy);

                var cellPos = new Vector3Int(cx, cy, 0);
                for (int layer = 0; layer < _outputs.Count; layer++)
                {
                    SurfaceKind target = _surfaces[layer];
                    int mask = (sw == target ? 1 : 0)
                             | (se == target ? 2 : 0)
                             | (nw == target ? 4 : 0)
                             | (ne == target ? 8 : 0);

                    TileBase nextTile = _maskTables[layer][mask];
                    if (_lastWritten[layer][cornerIdx] == nextTile) continue;

                    _lastWritten[layer][cornerIdx] = nextTile;
                    _outputs[layer].SetTile(cellPos, nextTile);
                    LastTileWriteCount++;
                }
            }

            _pendingCorners.Clear();
        }

        private SurfaceKind SampleClamped(int x, int y)
        {
            int sx = Mathf.Clamp(x, 0, _grid.Width - 1);
            int sy = Mathf.Clamp(y, 0, _grid.Height - 1);
            return _grid.GetSurface(sx, sy);
        }

        private void EnqueueCorner(int index)
        {
            if (_dirtyCorners[index]) return;
            _dirtyCorners[index] = true;
            _pendingCorners.Add(index);
        }

        public void Dispose()
        {
            foreach (var map in _outputs)
            {
                if (map == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(map.gameObject);
                else UnityEngine.Object.DestroyImmediate(map.gameObject);
            }
            _outputs.Clear();
            _maskTables.Clear();
            _surfaces.Clear();
            _lastWritten.Clear();
            _pendingCorners.Clear();
            _dirtyCorners = null;
            _grid = null;
        }
    }
}
