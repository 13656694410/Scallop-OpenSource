using System;
using System.Collections.Generic;
using Unity2DGems.Common;
using UnityEngine;

namespace Unity2DGems.FloorTransitions
{
    /// <summary>
    /// Maintains a logical-cell RGBA32 point-sampled texture (<c>_FloorConnections</c>)
    /// with incremental +2 cell halo dirty-rect uploads:
    ///   R = 8-neighborhood bitmask of same-elevation water cells
    ///   G = 8-neighborhood bitmask of same-elevation sand beach cells
    ///   B = 8-neighborhood bitmask of elevated cliff-edge drops facing lower water
    ///   A = 255 when paved and valid, 0 when forbidden/clipped
    /// </summary>
    public sealed class LogicalFloorConnectionMap : IDisposable
    {
        private static readonly Vector2Int[] Cardinal =
        {
            Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left
        };

        private static readonly int MapPropId = Shader.PropertyToID("_FloorConnections");
        private static readonly int SizePropId = Shader.PropertyToID("_FloorConnectionSize");
        private static readonly int WorldToGridPropId = Shader.PropertyToID("_FloorConnectionWorldToGrid");
        private static readonly int EnabledPropId = Shader.PropertyToID("_FloorConnectionEnabled");

        private readonly Material _material;
        private readonly Dictionary<int, Color32[]> _uploadBuffers = new Dictionary<int, Color32[]>();
        private Texture2D _texture;
        private IGrid2D _grid;

        public LogicalFloorConnectionMap(Material floorMaterial)
        {
            _material = floorMaterial ?? throw new ArgumentNullException(nameof(floorMaterial));
        }

        public void Initialize(IGrid2D grid, Vector3 gridOriginWorld, Vector3 cellStepX, Vector3 cellStepY)
        {
            DisposeTexture();
            _grid = grid ?? throw new ArgumentNullException(nameof(grid));

            int w = grid.Width;
            int h = grid.Height;
            _texture = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false, linear: true)
            {
                name = "LogicalFloorConnections_RGBA32",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            _material.SetTexture(MapPropId, _texture);
            _material.SetVector(SizePropId, new Vector4(w, h, 1f / w, 1f / h));
            _material.SetFloat(EnabledPropId, 1f);
            SetWorldBasis(gridOriginWorld, cellStepX, cellStepY);
            RefreshRect(0, 0, w, h);
        }

        public void SetWorldBasis(Vector3 origin, Vector3 dx, Vector3 dy)
        {
            var basis = Matrix4x4.identity;
            basis.SetColumn(0, new Vector4(dx.x, dx.y, dx.z, 0f));
            basis.SetColumn(1, new Vector4(dy.x, dy.y, dy.z, 0f));
            Vector3 z = Vector3.Cross(dx, dy).normalized;
            basis.SetColumn(2, new Vector4(z.x, z.y, z.z, 0f));
            basis.SetColumn(3, new Vector4(origin.x, origin.y, origin.z, 1f));
            _material.SetMatrix(WorldToGridPropId, basis.inverse);
        }

        /// <summary>
        /// Incrementally updates only the dirtied rectangle expanded by a 2-cell halo.
        /// </summary>
        public void RefreshRect(int x0, int y0, int x1, int y1)
        {
            if (_texture == null || _grid == null) return;
            int rx0 = Mathf.Max(0, x0 - 2);
            int ry0 = Mathf.Max(0, y0 - 2);
            int rx1 = Mathf.Min(_grid.Width, x1 + 2);
            int ry1 = Mathf.Min(_grid.Height, y1 + 2);
            if (rx1 <= rx0 || ry1 <= ry0) return;

            int count = (rx1 - rx0) * (ry1 - ry0);
            if (!_uploadBuffers.TryGetValue(count, out var buffer))
                _uploadBuffers[count] = buffer = new Color32[count];

            int i = 0;
            for (int y = ry0; y < ry1; y++)
            {
                for (int x = rx0; x < rx1; x++)
                    buffer[i++] = EncodeCell(x, y);
            }

            _texture.SetPixels32(rx0, ry0, rx1 - rx0, ry1 - ry0, buffer);
            _texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private Color32 EncodeCell(int x, int y)
        {
            SurfaceKind selfSurface = _grid.GetSurface(x, y);
            if (selfSurface == SurfaceKind.Water || selfSurface == SurfaceKind.Sand || selfSurface == SurfaceKind.CliffFace)
                return default;

            if (_grid.GetFloorMaterialId(x, y) <= 0)
                return new Color32(0, 0, 0, 255);

            byte levelShore = 0;
            byte sand = 0;
            byte cliff = 0;
            byte elev = _grid.GetElevation(x, y);

            for (int side = 0; side < 4; side++)
            {
                Vector2Int dir = Cardinal[side];
                Vector2Int diag = dir + Cardinal[(side + 1) & 3];

                int nx = x + dir.x, ny = y + dir.y;
                if (_grid.InBounds(nx, ny))
                {
                    if (_grid.GetElevation(nx, ny) == elev && _grid.GetSurface(nx, ny) == SurfaceKind.Sand)
                        sand |= (byte)(1 << side);
                    if (_grid.GetElevation(nx, ny) == elev && _grid.GetSurface(nx, ny) == SurfaceKind.Water)
                        levelShore |= (byte)(1 << side);
                    if (elev > 0 && FacesLowerWater(x, y, elev, dir.x, dir.y))
                        cliff |= (byte)(1 << side);
                }

                int dx = x + diag.x, dy = y + diag.y;
                if (_grid.InBounds(dx, dy))
                {
                    if (_grid.GetElevation(dx, dy) == elev && _grid.GetSurface(dx, dy) == SurfaceKind.Sand)
                        sand |= (byte)(1 << (side + 4));
                    if (_grid.GetElevation(dx, dy) == elev && _grid.GetSurface(dx, dy) == SurfaceKind.Water)
                        levelShore |= (byte)(1 << (side + 4));
                    if (elev > 0 && FacesLowerWater(x, y, elev, diag.x, diag.y))
                        cliff |= (byte)(1 << (side + 4));
                }
            }

            return new Color32(levelShore, sand, cliff, 255);
        }

        private bool FacesLowerWater(int x, int y, byte selfElev, int stepX, int stepY)
        {
            for (int dist = 1; dist <= 2; dist++)
            {
                int sx = x + stepX * dist;
                int sy = y + stepY * dist;
                if (!_grid.InBounds(sx, sy)) break;
                if (_grid.GetElevation(sx, sy) < selfElev && _grid.GetSurface(sx, sy) == SurfaceKind.Water)
                    return true;
            }
            return false;
        }

        private void DisposeTexture()
        {
            if (_texture == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(_texture);
            else UnityEngine.Object.DestroyImmediate(_texture);
            _texture = null;
        }

        public void Dispose()
        {
            if (_material != null) _material.SetFloat(EnabledPropId, 0f);
            DisposeTexture();
            _uploadBuffers.Clear();
        }
    }
}
