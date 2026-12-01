using System;

namespace Unity2DGems.ProceduralWorldGen
{
    /// <summary>
    /// Base logical terrain categories. Persisted maps only need to save this single byte per cell;
    /// Sea / River / Lake semantics are derived dynamically at load time by <see cref="WaterBodyClassifier"/>.
    /// </summary>
    public enum TerrainType : byte
    {
        Water = 0,
        Grass = 1,
        Flower = 2,
        Dirt = 3,
        Sand = 4
    }

    /// <summary>
    /// Derived water semantics computed without adding any extra save-file fields.
    /// </summary>
    public enum WaterBodyKind : byte
    {
        None = 0,
        Lake = 1,
        River = 2,
        Sea = 3
    }

    /// <summary>
    /// Supported world generation archetypes.
    /// </summary>
    public enum WorldRegionPreset
    {
        /// <summary>
        /// Priority-frontier connected island with exact terrain quotas (supports small to large maps 8x8..512x512).
        /// </summary>
        FrontierIsland = 0,

        /// <summary>
        /// Layered eastern coast, widening west-to-east river with tributaries, twin safe bridges,
        /// optimal N-S highway, and BFS-guarded raised plateaus (minimum 96x64, recommended 384x256).
        /// </summary>
        EasternCoast = 1,

        /// <summary>
        /// Polar-harmonic southwest mega-lake, shore-hugging roadside spawn, 4-cell dry-margin inland ponds,
        /// and BFS-guarded raised plateaus (minimum 96x64, recommended 384x256).
        /// </summary>
        MirrorLake = 2
    }

    public static class TerrainRules
    {
        public const int Count = 5;

        public static bool IsKnown(TerrainType terrain) { return (byte)terrain < Count; }
        public static bool IsWater(TerrainType terrain) { return terrain == TerrainType.Water; }
        public static bool CanWalk(TerrainType terrain) { return IsKnown(terrain) && terrain != TerrainType.Water; }

        /// <summary>
        /// Non-sand land cells adjacent to water can optionally act as blocked shore banks
        /// (preventing characters from clipping halfway over water edges while keeping sandy beaches walkable).
        /// </summary>
        public static bool BlocksWaterNeighbour(TerrainType terrain, bool blocksShore)
        {
            return blocksShore && terrain != TerrainType.Sand;
        }

        public static string Key(TerrainType terrain)
        {
            switch (terrain)
            {
                case TerrainType.Water: return "water";
                case TerrainType.Grass: return "grass";
                case TerrainType.Flower: return "flower";
                case TerrainType.Dirt: return "dirt";
                case TerrainType.Sand: return "sand";
                default: throw new ArgumentOutOfRangeException(nameof(terrain));
            }
        }
    }

    /// <summary>
    /// Immutable generation configuration. Invalid parameters are rejected explicitly rather than silently clamped.
    /// </summary>
    public sealed class WorldGenSettings
    {
        public const int MinDimension = 8;
        public const int MaxDimension = 512;
        public const int MaxCells = 262144;

        public int Width { get; }
        public int Height { get; }
        public int Seed { get; }
        public WorldRegionPreset Region { get; }
        public int WaterPercent { get; }
        public int FlowerPercent { get; }
        public int DirtPercent { get; }
        public int PatchScale { get; }
        public int SpawnRadius { get; }
        public int RoadWidth { get; }
        public int StarterPlotSize { get; }
        public bool GenerateRoad { get; }
        public bool GeneratePlateaus { get; }
        public bool BlocksShore { get; }

        public WorldGenSettings(
            int width = 192,
            int height = 128,
            int seed = 20261201,
            WorldRegionPreset region = WorldRegionPreset.FrontierIsland,
            int waterPercent = 20,
            int flowerPercent = 12,
            int dirtPercent = 18,
            int patchScale = 8,
            int spawnRadius = 4,
            int roadWidth = 8,
            int starterPlotSize = 10,
            bool generateRoad = true,
            bool generatePlateaus = true,
            bool blocksShore = true)
        {
            Width = width;
            Height = height;
            Seed = seed;
            Region = region;
            WaterPercent = waterPercent;
            FlowerPercent = flowerPercent;
            DirtPercent = dirtPercent;
            PatchScale = patchScale;
            SpawnRadius = spawnRadius;
            RoadWidth = roadWidth;
            StarterPlotSize = starterPlotSize;
            GenerateRoad = generateRoad;
            GeneratePlateaus = generatePlateaus;
            BlocksShore = blocksShore;
        }

        public static WorldGenSettings FrontierPreset(int seed, int width = 192, int height = 128)
        {
            return new WorldGenSettings(
                width: width, height: height, seed: seed,
                region: WorldRegionPreset.FrontierIsland,
                waterPercent: 20, flowerPercent: 12, dirtPercent: 18,
                patchScale: 8, spawnRadius: 4,
                generateRoad: false, generatePlateaus: false, blocksShore: false);
        }

        public static WorldGenSettings EasternCoastPreset(int seed, int width = 384, int height = 256)
        {
            return new WorldGenSettings(
                width: width, height: height, seed: seed,
                region: WorldRegionPreset.EasternCoast,
                waterPercent: 22, flowerPercent: 1, dirtPercent: 12,
                patchScale: 8, spawnRadius: 4,
                roadWidth: 8, starterPlotSize: 10,
                generateRoad: true, generatePlateaus: true, blocksShore: true);
        }

        public static WorldGenSettings MirrorLakePreset(int seed, int width = 384, int height = 256)
        {
            return new WorldGenSettings(
                width: width, height: height, seed: seed,
                region: WorldRegionPreset.MirrorLake,
                waterPercent: 20, flowerPercent: 0, dirtPercent: 4,
                patchScale: 8, spawnRadius: 4,
                roadWidth: 8, starterPlotSize: 10,
                generateRoad: true, generatePlateaus: true, blocksShore: true);
        }

        /// <summary>
        /// Exact target tile quota for <see cref="WorldRegionPreset.FrontierIsland"/>.
        /// Rounding residue is absorbed by grass so totals sum strictly to Width * Height.
        /// </summary>
        public int TargetCount(TerrainType terrain)
        {
            int n = checked(Width * Height);
            switch (terrain)
            {
                case TerrainType.Water: return (int)((long)n * WaterPercent / 100);
                case TerrainType.Flower: return (int)((long)n * FlowerPercent / 100);
                case TerrainType.Dirt: return (int)((long)n * DirtPercent / 100);
                case TerrainType.Sand: return 0;
                case TerrainType.Grass:
                    return n - TargetCount(TerrainType.Water) - TargetCount(TerrainType.Flower) - TargetCount(TerrainType.Dirt);
                default:
                    throw new ArgumentOutOfRangeException(nameof(terrain));
            }
        }
    }

    /// <summary>
    /// Cross-platform bit-exact deterministic hashing and lattice noise.
    /// Avoids System.Random / UnityEngine.Random / Mathf.PerlinNoise floating-point drift across CPUs and runtimes.
    /// </summary>
    public static class DeterministicHash
    {
        public static uint HashUInt(int seed, int x, int y, int salt = 0)
        {
            unchecked
            {
                uint v = (uint)seed
                    ^ (uint)x * 0x9E3779B9u
                    ^ (uint)y * 0x85EBCA6Bu
                    ^ (uint)salt * 0xC2B2AE35u;
                v ^= v >> 16;
                v *= 0x7FEB352Du;
                v ^= v >> 15;
                v *= 0x846CA68Bu;
                v ^= v >> 16;
                return v;
            }
        }

        public static int Hash16(int x, int y, int seed, int channel)
        {
            return (int)(HashUInt(seed, x, y, channel + 1) & 65535u);
        }

        public static double Unit(int seed, int x, int y, int salt)
        {
            return HashUInt(seed, x, y, salt) / (double)uint.MaxValue;
        }

        public static double Smooth(double t) { return t * t * (3.0 - 2.0 * t); }
        public static double Lerp(double a, double b, double t) { return a + (b - a) * t; }

        /// <summary>
        /// Smooth 1D wave in [-1, 1] used for low-frequency coastlines and river meandering.
        /// </summary>
        public static double Wave(int seed, double t, int salt)
        {
            int i = (int)Math.Floor(t);
            return 2.0 * Lerp(Unit(seed, i, 0, salt), Unit(seed, i + 1, 0, salt), Smooth(t - i)) - 1.0;
        }

        /// <summary>
        /// Smooth 2D value noise in [0, 1] built on the exact uint avalanche hash.
        /// </summary>
        public static double ValueNoise2D(int seed, double x, double y, int salt)
        {
            int ix = (int)Math.Floor(x);
            int iy = (int)Math.Floor(y);
            double tx = Smooth(x - ix);
            double ty = Smooth(y - iy);
            double a = Lerp(Unit(seed, ix, iy, salt), Unit(seed, ix + 1, iy, salt), tx);
            double b = Lerp(Unit(seed, ix, iy + 1, salt), Unit(seed, ix + 1, iy + 1, salt), tx);
            return Lerp(a, b, ty);
        }

        /// <summary>
        /// Pure integer 2-octave lattice noise (0..65535) with zero floating-point operations.
        /// </summary>
        public static int IntLatticeNoise(int x, int y, int scale, int seed, int channel)
        {
            int a = IntValueNoise(x, y, scale, seed, channel);
            int b = IntValueNoise(x, y, Math.Max(2, scale / 2), seed, channel + 7);
            return (a * 3 + b) / 4;
        }

        static int IntValueNoise(int x, int y, int scale, int seed, int channel)
        {
            int gx = x / scale;
            int gy = y / scale;
            int fx = x % scale;
            int fy = y % scale;
            int a = IntLerp(Hash16(gx, gy, seed, channel), Hash16(gx + 1, gy, seed, channel), fx, scale);
            int b = IntLerp(Hash16(gx, gy + 1, seed, channel), Hash16(gx + 1, gy + 1, seed, channel), fx, scale);
            return IntLerp(a, b, fy, scale);
        }

        static int IntLerp(int a, int b, int fraction, int scale)
        {
            return a + (b - a) * fraction / scale;
        }
    }
}
