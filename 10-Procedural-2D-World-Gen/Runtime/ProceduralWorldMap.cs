using System;
using System.Globalization;

namespace Unity2DGems.ProceduralWorldGen
{
    /// <summary>
    /// Immutable generated world layout. Completely engine-agnostic (no UnityEngine objects, actors, or save state).
    /// Coordinate convention: index = y * Width + x, where y=0 is the southern edge and y=Height-1 is north.
    /// </summary>
    public sealed class ProceduralWorldMap
    {
        readonly TerrainType[] _terrain;
        readonly bool[] _bridges;
        readonly bool[] _roads;
        readonly byte[] _elevation;
        readonly WaterBodyKind[] _waterKinds;

        public WorldGenSettings Settings { get; }
        public int Width { get { return Settings.Width; } }
        public int Height { get { return Settings.Height; } }
        public int CellCount { get { return _terrain.Length; } }
        public int SpawnX { get; }
        public int SpawnY { get; }

        public ProceduralWorldMap(
            WorldGenSettings settings,
            int spawnX,
            int spawnY,
            TerrainType[] terrain,
            bool[] bridges = null,
            bool[] roads = null,
            byte[] elevation = null,
            WaterBodyKind[] waterKinds = null)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (settings.Width < WorldGenSettings.MinDimension || settings.Width > WorldGenSettings.MaxDimension ||
                settings.Height < WorldGenSettings.MinDimension || settings.Height > WorldGenSettings.MaxDimension)
                throw new ArgumentException("Dimensions outside supported limits.", nameof(settings));

            int n = checked(settings.Width * settings.Height);
            if (terrain == null) throw new ArgumentNullException(nameof(terrain));
            if (terrain.Length != n) throw new ArgumentException("Terrain length must equal width * height.", nameof(terrain));
            if (bridges != null && bridges.Length != n) throw new ArgumentException("Bridge length must equal width * height.", nameof(bridges));
            if (roads != null && roads.Length != n) throw new ArgumentException("Road length must equal width * height.", nameof(roads));
            if (elevation != null && elevation.Length != n) throw new ArgumentException("Elevation length must equal width * height.", nameof(elevation));
            if (waterKinds != null && waterKinds.Length != n) throw new ArgumentException("WaterKinds length must equal width * height.", nameof(waterKinds));

            Settings = settings;
            SpawnX = spawnX;
            SpawnY = spawnY;
            _terrain = (TerrainType[])terrain.Clone();
            _bridges = bridges == null ? new bool[n] : (bool[])bridges.Clone();
            _roads = roads == null ? new bool[n] : (bool[])roads.Clone();
            _elevation = elevation == null ? new byte[n] : (byte[])elevation.Clone();
            _waterKinds = waterKinds == null
                ? WaterBodyClassifier.Classify(_terrain, Width, Height, settings.Region == WorldRegionPreset.EasternCoast, settings.Seed)
                : (WaterBodyKind[])waterKinds.Clone();
        }

        public bool InBounds(int x, int y) { return x >= 0 && y >= 0 && x < Width && y < Height; }

        public int Index(int x, int y)
        {
            if (!InBounds(x, y)) throw new ArgumentOutOfRangeException("coordinates");
            return y * Width + x;
        }

        public TerrainType At(int x, int y) { return _terrain[Index(x, y)]; }
        public TerrainType AtIndex(int index) { return _terrain[index]; }
        public bool HasBridge(int x, int y) { return _bridges[Index(x, y)]; }
        public bool HasRoad(int x, int y) { return _roads[Index(x, y)]; }
        public byte ElevationAt(int x, int y) { return _elevation[Index(x, y)]; }
        public byte ElevationAtIndex(int index) { return _elevation[index]; }
        public WaterBodyKind WaterKindAt(int x, int y) { return _waterKinds[Index(x, y)]; }
        public WaterBodyKind WaterKindAtIndex(int index) { return _waterKinds[index]; }

        public TerrainType[] CopyTerrain() { return (TerrainType[])_terrain.Clone(); }
        public bool[] CopyBridges() { return (bool[])_bridges.Clone(); }
        public bool[] CopyRoads() { return (bool[])_roads.Clone(); }
        public byte[] CopyElevation() { return (byte[])_elevation.Clone(); }
        public WaterBodyKind[] CopyWaterKinds() { return (WaterBodyKind[])_waterKinds.Clone(); }

        public bool IsCliffFace(int x, int y)
        {
            return IsCliffFace(_elevation, Width, Height, x, y);
        }

        public bool CanStand(int x, int y)
        {
            if (!InBounds(x, y)) return false;
            if (ElevationAt(x, y) != 0 || IsCliffFace(x, y)) return false;
            return CanStandTerrain(_terrain, Width, Height, x, y, Settings.BlocksShore, _bridges, _roads);
        }

        /// <summary>
        /// A south-facing cliff facade occupies the lower cell directly south of a raised plateau.
        /// </summary>
        public static bool IsCliffFace(byte[] elevation, int width, int height, int x, int y)
        {
            if (elevation == null || x < 0 || x >= width || y < 0 || y >= height - 1) return false;
            int at = y * width + x;
            return elevation[at] == 0 && elevation[at + width] > 0;
        }

        /// <summary>
        /// Shared walkability predicate across generators, rollback checks, and the final map validator.
        /// Bridges and roads override water / shore-bank blocking.
        /// </summary>
        public static bool CanStandTerrain(
            TerrainType[] cells,
            int width,
            int height,
            int x,
            int y,
            bool blocksShore,
            bool[] bridges = null,
            bool[] roads = null)
        {
            if (cells == null || x < 0 || y < 0 || x >= width || y >= height) return false;
            int idx = y * width + x;
            if (bridges != null && bridges[idx]) return true;
            if (roads != null && roads[idx]) return true;

            TerrainType terrain = cells[idx];
            if (!TerrainRules.IsKnown(terrain) || !TerrainRules.CanWalk(terrain)) return false;

            if (TerrainRules.BlocksWaterNeighbour(terrain, blocksShore))
            {
                if (x > 0 && TerrainRules.IsWater(cells[idx - 1])) return false;
                if (x + 1 < width && TerrainRules.IsWater(cells[idx + 1])) return false;
                if (y > 0 && TerrainRules.IsWater(cells[idx - width])) return false;
                if (y + 1 < height && TerrainRules.IsWater(cells[idx + width])) return false;
            }

            return true;
        }

        /// <summary>
        /// Deterministic 64-bit FNV-1a layout fingerprint for regression tests and cross-platform determinism checks.
        /// </summary>
        public string ComputeFingerprint()
        {
            ulong hash = 14695981039346656037UL;
            AddInt(ref hash, (int)Settings.Region);
            AddInt(ref hash, Width);
            AddInt(ref hash, Height);
            AddInt(ref hash, Settings.Seed);
            AddInt(ref hash, Settings.WaterPercent);
            AddInt(ref hash, Settings.FlowerPercent);
            AddInt(ref hash, Settings.DirtPercent);
            AddInt(ref hash, Settings.PatchScale);
            AddInt(ref hash, Settings.SpawnRadius);
            AddInt(ref hash, SpawnX);
            AddInt(ref hash, SpawnY);

            unchecked
            {
                for (int i = 0; i < _terrain.Length; i++)
                    hash = (hash ^ (byte)_terrain[i]) * 1099511628211UL;
                for (int i = 0; i < _bridges.Length; i++)
                    hash = (hash ^ (_bridges[i] ? 1UL : 0UL)) * 1099511628211UL;
                for (int i = 0; i < _roads.Length; i++)
                    hash = (hash ^ (_roads[i] ? 1UL : 0UL)) * 1099511628211UL;
                for (int i = 0; i < _elevation.Length; i++)
                    hash = (hash ^ _elevation[i]) * 1099511628211UL;
            }

            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        static void AddInt(ref ulong hash, int value)
        {
            unchecked
            {
                for (int i = 0; i < 4; i++)
                    hash = (hash ^ (byte)((uint)value >> (i * 8))) * 1099511628211UL;
            }
        }
    }
}
