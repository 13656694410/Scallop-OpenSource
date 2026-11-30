using System;
using System.Collections.Generic;
using Unity2DGems.Common;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Unity2DGems.FloorTransitions
{
    /// <summary>
    /// Solves base-tile square corners bleeding underneath semi-transparent dual-grid grass edges:
    /// 1) Places a half-cell shifted (-0.5, -0.5) dual-grid grass-fringe Tilemap whose transparent pixels reveal live seasonal grass.
    /// 2) Splits border floor cells onto a 0.5x0.5 remainder Tilemap, drawing ONLY interior 1/4 quadrants (mask == 0 || mask == 15)
    ///    and hollowing out quadrants covered by transparent grass fringes.
    /// 3) Includes an automatic 16x16 periodic luminance-gradient normal generator for custom sprites lacking a _NormalMap.
    /// </summary>
    public sealed class HalfGridRemainderLayer : IDisposable
    {
        private readonly Tilemap _edgeTilemap;
        private readonly Tilemap _halfRemainderTilemap;
        private readonly Dictionary<Sprite, Tile[]> _quarterCache = new Dictionary<Sprite, Tile[]>();
        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private readonly HashSet<int> _splitCells = new HashSet<int>();

        private IGrid2D _grid;
        private byte[] _cornerMasks;

        public HalfGridRemainderLayer(Tilemap edgeDualTilemap, Tilemap halfRemainderTilemap)
        {
            _edgeTilemap = edgeDualTilemap ?? throw new ArgumentNullException(nameof(edgeDualTilemap));
            _halfRemainderTilemap = halfRemainderTilemap ?? throw new ArgumentNullException(nameof(halfRemainderTilemap));

            // Configure 0.5x0.5 sub-quadrant grid if attached to a dedicated Grid
            if (_halfRemainderTilemap.layoutGrid != null && _halfRemainderTilemap.layoutGrid != _edgeTilemap.layoutGrid)
                _halfRemainderTilemap.layoutGrid.cellSize = new Vector3(0.5f, 0.5f, 1f);
        }

        public void Reset(IGrid2D grid)
        {
            _edgeTilemap.ClearAllTiles();
            _halfRemainderTilemap.ClearAllTiles();
            _splitCells.Clear();
            _grid = grid ?? throw new ArgumentNullException(nameof(grid));
            _cornerMasks = new byte[(grid.Width + 1) * (grid.Height + 1)];
        }

        /// <summary>
        /// Updates dual-grid corner (cx, cy) and returns its 4-bit paved mask (SW=1, SE=2, NW=4, NE=8).
        /// </summary>
        public int RefreshCorner(int cx, int cy, TileBase[] grassEdgeMaskTiles)
        {
            int sw = SampleFloor(cx - 1, cy - 1);
            int se = SampleFloor(cx, cy - 1);
            int nw = SampleFloor(cx - 1, cy);
            int ne = SampleFloor(cx, cy);

            int mask = (sw > 0 ? 1 : 0) | (se > 0 ? 2 : 0) | (nw > 0 ? 4 : 0) | (ne > 0 ? 8 : 0);
            int idx = cy * (_grid.Width + 1) + cx;
            _cornerMasks[idx] = (byte)mask;

            TileBase edgeTile = (grassEdgeMaskTiles != null && mask > 0 && mask < 15)
                ? grassEdgeMaskTiles[mask]
                : null;
            _edgeTilemap.SetTile(new Vector3Int(cx, cy, 0), edgeTile);
            return mask;
        }

        /// <summary>
        /// Computes which of the 4 quadrants (SW=1, SE=2, NW=4, NE=8) of logical cell (x, y)
        /// can keep an opaque square base piece without poking through transparent grass fringes.
        /// Returns 15 when the entire 16x16 base tile is safe; returns 1..14 when base tile must be hidden
        /// on the main Tilemap and replaced by 1/4 quadrants on the 0.5x0.5 remainder Tilemap.
        /// </summary>
        public int ComputeOpaqueQuadrants(int x, int y)
        {
            int stride = _grid.Width + 1;
            int baseIdx = y * stride + x;
            return (NeedsSquare(baseIdx) ? 1 : 0)
                 | (NeedsSquare(baseIdx + 1) ? 2 : 0)
                 | (NeedsSquare(baseIdx + stride) ? 4 : 0)
                 | (NeedsSquare(baseIdx + stride + 1) ? 8 : 0);
        }

        public void SyncCellRemainders(Vector3Int cell, Sprite fullFloorSprite, Color tint, int quadrants)
        {
            int cellIndex = cell.y * _grid.Width + cell.x;
            bool requiresSplit = fullFloorSprite != null && quadrants != 0 && quadrants != 15;

            if (requiresSplit) _splitCells.Add(cellIndex);
            else if (!_splitCells.Remove(cellIndex)) return;

            for (int q = 0; q < 4; q++)
            {
                var subPos = new Vector3Int(cell.x * 2 + (q & 1), cell.y * 2 + (q >> 1), 0);
                Tile tile = requiresSplit && (quadrants & (1 << q)) != 0
                    ? GetOrCreateQuarterTile(fullFloorSprite, q)
                    : null;

                if (_halfRemainderTilemap.GetTile(subPos) != tile)
                    _halfRemainderTilemap.SetTile(subPos, tile);
                if (tile != null)
                    _halfRemainderTilemap.SetColor(subPos, tint);
            }
        }

        /// <summary>
        /// Generates a linear tangent-space normal map from 16x16 periodic pixel luminance differences
        /// whenever custom pixel art does not provide a hand-authored _NormalMap.
        /// </summary>
        public static Texture2D BuildReliefNormalMap(Texture2D readableAlbedo, int cellSize = 16, float strength = 2.2f)
        {
            int w = readableAlbedo.width;
            int h = readableAlbedo.height;
            Color32[] src = readableAlbedo.GetPixels32();
            var dst = new Color32[src.Length];

            float HeightAt(int tx0, int ty0, int lx, int ly)
            {
                int px = tx0 + ((lx % cellSize + cellSize) % cellSize);
                int py = ty0 + ((ly % cellSize + cellSize) % cellSize);
                Color32 c = src[Mathf.Clamp(py, 0, h - 1) * w + Mathf.Clamp(px, 0, w - 1)];
                return (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;
            }

            for (int y = 0; y < h; y++)
            {
                int ty0 = (y / cellSize) * cellSize;
                int ly = y - ty0;
                for (int x = 0; x < w; x++)
                {
                    int tx0 = (x / cellSize) * cellSize;
                    int lx = x - tx0;
                    Color32 c = src[y * w + x];
                    if (c.a < 8)
                    {
                        dst[y * w + x] = new Color32(128, 128, 255, 255);
                        continue;
                    }

                    float dx = (HeightAt(tx0, ty0, lx - 1, ly) - HeightAt(tx0, ty0, lx + 1, ly)) * strength;
                    float dy = (HeightAt(tx0, ty0, lx, ly - 1) - HeightAt(tx0, ty0, lx, ly + 1)) * strength;
                    Vector3 n = new Vector3(dx, dy, 1f).normalized;
                    dst[y * w + x] = new Color32(
                        (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f),
                        255);
                }
            }

            var normalTex = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                filterMode = FilterMode.Point,
                wrapMode = readableAlbedo.wrapMode,
                name = readableAlbedo.name + "_ReliefNormal"
            };
            normalTex.SetPixels32(dst);
            normalTex.Apply(false, false);
            return normalTex;
        }

        public static Sprite AttachNormalMap(Sprite source, Texture2D normalAtlas)
        {
            var rect = source.rect;
            var secondary = new[]
            {
                new SecondarySpriteTexture { name = "_NormalMap", texture = normalAtlas }
            };
            return Sprite.Create(
                source.texture,
                rect,
                new Vector2(source.pivot.x / rect.width, source.pivot.y / rect.height),
                source.pixelsPerUnit,
                0,
                SpriteMeshType.FullRect,
                source.border,
                false,
                secondary);
        }

        private bool NeedsSquare(int cornerIndex)
        {
            int mask = _cornerMasks[cornerIndex] & 15;
            return mask == 0 || mask == 15;
        }

        private int SampleFloor(int x, int y)
        {
            return _grid.InBounds(x, y) ? _grid.GetFloorMaterialId(x, y) : 0;
        }

        private Tile GetOrCreateQuarterTile(Sprite source, int quadrant)
        {
            if (!_quarterCache.TryGetValue(source, out var variants))
                _quarterCache[source] = variants = new Tile[4];
            if (variants[quadrant] != null) return variants[quadrant];

            Rect rect = source.textureRect;
            Vector2 half = rect.size * 0.5f;
            var subRect = new Rect(rect.x + (quadrant & 1) * half.x, rect.y + (quadrant >> 1) * half.y, half.x, half.y);

            var secondary = new SecondarySpriteTexture[source.GetSecondaryTextureCount()];
            source.GetSecondaryTextures(secondary);

            var subSprite = Sprite.Create(
                source.texture, subRect, new Vector2(0.5f, 0.5f), source.pixelsPerUnit,
                0, SpriteMeshType.FullRect, Vector4.zero, false, secondary);
            subSprite.hideFlags = HideFlags.HideAndDontSave;
            subSprite.name = $"{source.name}_q{quadrant}";

            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.hideFlags = HideFlags.HideAndDontSave;
            tile.sprite = subSprite;
            tile.flags = TileFlags.None;
            tile.colliderType = Tile.ColliderType.None;

            _ownedAssets.Add(subSprite);
            _ownedAssets.Add(tile);
            variants[quadrant] = tile;
            return tile;
        }

        public void Dispose()
        {
            foreach (var obj in _ownedAssets)
            {
                if (obj == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
                else UnityEngine.Object.DestroyImmediate(obj);
            }
            _ownedAssets.Clear();
            _quarterCache.Clear();
            _splitCells.Clear();
        }
    }
}
