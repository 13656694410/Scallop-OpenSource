using System;
using System.Collections.Generic;

namespace Unity2DGems.ProceduralWorldGen
{
    /// <summary>
    /// Six distinct plateau silhouette archetypes constructed from 2x2 coarse logical-cell blocks.
    /// Coarse 2-row thickness guarantees clean 2-row south cliff facades without thin 1-cell sprite artifacts.
    /// </summary>
    public enum PlateauShape
    {
        WideMesa = 0,
        LongRidge = 1,
        Elbow = 2,
        Notched = 3,
        OffsetSteps = 4,
        Rounded = 5
    }

    public sealed class PlateauFootprint
    {
        readonly bool[] _cells;
        public int Width { get; }
        public int Height { get; }
        public int CellCount { get; }

        internal PlateauFootprint(int width, int height, bool[] cells, int count)
        {
            Width = width;
            Height = height;
            _cells = cells;
            CellCount = count;
        }

        public bool Contains(int x, int y)
        {
            return x >= 0 && y >= 0 && x < Width && y < Height && _cells[y * Width + x];
        }
    }

    public static class PlateauShapes
    {
        public const int Count = 6;
        public const int SizeCount = 3;

        public static PlateauFootprint Create(PlateauShape shape, int sizeVariant, bool mirrorX = false)
        {
            if ((int)shape < 0 || (int)shape >= Count) throw new ArgumentOutOfRangeException(nameof(shape));
            if (sizeVariant < 0 || sizeVariant >= SizeCount) throw new ArgumentOutOfRangeException(nameof(sizeVariant));

            int coarseW, coarseH;
            switch (shape)
            {
                case PlateauShape.WideMesa:
                    coarseW = 6 + sizeVariant; coarseH = 3 + sizeVariant; break;
                case PlateauShape.LongRidge:
                    coarseW = 6 + sizeVariant; coarseH = 2; break;
                case PlateauShape.Elbow:
                case PlateauShape.Rounded:
                    coarseW = 5 + sizeVariant; coarseH = 4 + sizeVariant; break;
                default:
                    coarseW = 6 + sizeVariant; coarseH = 4 + sizeVariant; break;
            }

            int width = coarseW * 2;
            int height = coarseH * 2;
            int count = 0;
            var cells = new bool[width * height];

            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int cx = (mirrorX ? width - 1 - x : x) / 2;
                int cy = y / 2;
                if (!ContainsCoarse(shape, sizeVariant, cx, cy, coarseW, coarseH)) continue;
                cells[y * width + x] = true;
                count++;
            }

            return new PlateauFootprint(width, height, cells, count);
        }

        static bool ContainsCoarse(PlateauShape shape, int size, int x, int y, int width, int height)
        {
            switch (shape)
            {
                case PlateauShape.WideMesa:
                case PlateauShape.LongRidge:
                    return true;
                case PlateauShape.Elbow:
                    return x < 2 || y < 2;
                case PlateauShape.Notched:
                    return y < height - (size == 2 ? 3 : 2) || x < 2 || x >= width - 2;
                case PlateauShape.OffsetSteps:
                    int start = ((width - 4) * y + (height - 1) / 2) / (height - 1);
                    return x >= start && x < start + 4;
                default:
                    int depth = Math.Min(y, height - 1 - y);
                    int inset = size == 2 ? Math.Max(0, 2 - depth) : (depth == 0 ? 1 : 0);
                    return x >= inset && x < width - inset;
            }
        }
    }

    /// <summary>
    /// Step 3 — Optimal N-S Highway Column Scoring + Raised Plateaus with Live BFS Rollback:
    ///   - Highway scans every full-height strip, penalizing water crossings (x4) and deviation from preferred axis.
    ///   - Plateaus are shuffled from 6 distinct 2x2 coarse silhouettes, tested against a 2-cell clearance envelope,
    ///     and immediately verified via full-map lowland BFS (including south cliff faces!).
    ///   - If a candidate plateau cuts off even a single walkable tile, it is rolled back cleanly (elevation=0).
    /// </summary>
    public static class RoadAndPlateauBuilder
    {
        public static bool[] BuildHighway(
            WorldGenSettings settings,
            TerrainType[] terrain,
            bool[] bridges,
            int spawnX,
            int spawnY,
            double preferredXFraction = 0.40)
        {
            int width = settings.Width;
            int height = settings.Height;
            int roadWidth = settings.RoadWidth;
            var roads = new bool[terrain.Length];
            if (roadWidth <= 0 || roadWidth >= width) return roads;

            int starterX = FindStarterPlotX(terrain, bridges, width, height, settings.StarterPlotSize);
            int best = -1;
            double bestScore = double.MaxValue;
            double preferred = width * preferredXFraction;

            for (int left = 0; left + roadWidth <= width; left++)
            {
                int right = left + roadWidth - 1;
                if (right >= spawnX - settings.SpawnRadius && left <= spawnX + settings.SpawnRadius) continue;
                if (starterX >= 0 && settings.StarterPlotSize > 0
                    && right >= starterX - 1 && left <= starterX + settings.StarterPlotSize) continue;

                int water = 0;
                bool connected = false;
                bool bridgeOverlap = false;

                for (int y = 0; y < height; y++)
                for (int x = Math.Max(0, left - 1); x <= Math.Min(width - 1, right + 1); x++)
                {
                    int idx = y * width + x;
                    if (bridges != null && bridges[idx]) bridgeOverlap = true;
                    if (x < left || x > right) continue;
                    if (terrain[idx] == TerrainType.Water) water++;
                    connected |= ProceduralWorldMap.CanStandTerrain(terrain, width, height, x, y, settings.BlocksShore, bridges);
                }

                if (bridgeOverlap || !connected) continue;

                double score = water * 4.0 + Math.Abs(left + roadWidth * 0.5 - preferred);
                if (score < bestScore)
                {
                    best = left;
                    bestScore = score;
                }
            }

            if (best < 0)
                throw new InvalidOperationException("Map is too narrow or obstructed to place a full-height highway.");

            for (int y = 0; y < height; y++)
            for (int x = best; x < best + roadWidth; x++)
                roads[y * width + x] = true;

            return roads;
        }

        public static byte[] BuildPlateaus(
            WorldGenSettings settings,
            TerrainType[] terrain,
            bool[] bridges,
            bool[] roads,
            int spawnX,
            int spawnY)
        {
            int width = settings.Width;
            int height = settings.Height;
            var elevation = new byte[terrain.Length];
            if (width < 32 || height < 32) return elevation;

            int target = Math.Max(1, Math.Min(5, terrain.Length / 30000 + 1));

            // Seed-shuffled deck guarantees distinct silhouettes before any shape repeats
            var shapes = new PlateauShape[PlateauShapes.Count];
            for (int i = 0; i < shapes.Length; i++) shapes[i] = (PlateauShape)i;
            for (int i = shapes.Length - 1; i > 0; i--)
            {
                int other = (int)(DeterministicHash.HashUInt(settings.Seed, i, 0, 1210) % (uint)(i + 1));
                PlateauShape tmp = shapes[i];
                shapes[i] = shapes[other];
                shapes[other] = tmp;
            }

            var candidateCells = new List<int>(256);
            var seen = new bool[terrain.Length];
            var queue = new int[terrain.Length];
            int placed = 0;

            for (int attempt = 0; attempt < 1536 && placed < target; attempt++)
            {
                int size = (int)(DeterministicHash.HashUInt(settings.Seed, attempt, 0, 1201) % PlateauShapes.SizeCount);
                bool mirror = (DeterministicHash.HashUInt(settings.Seed, attempt, 0, 1202) & 1u) != 0;
                PlateauFootprint fp = PlateauShapes.Create(shapes[placed % shapes.Length], size, mirror);

                int cx, cy;
                if (placed == 0 && attempt < 512)
                {
                    // Place the first plateau within a short scenic walk from spawn
                    cx = spawnX + (int)(DeterministicHash.HashUInt(settings.Seed, attempt, 0, 1203) % 65u) - 32;
                    cy = spawnY + (int)(DeterministicHash.HashUInt(settings.Seed, attempt, 0, 1204) % 65u) - 32;
                }
                else
                {
                    cx = (int)(DeterministicHash.HashUInt(settings.Seed, attempt, 0, 1203) % (uint)width);
                    cy = (int)(DeterministicHash.HashUInt(settings.Seed, attempt, 0, 1204) % (uint)height);
                }

                int left = cx - fp.Width / 2;
                int right = left + fp.Width - 1;
                int bottom = cy - fp.Height / 2;
                int top = bottom + fp.Height - 1;
                if (left < 4 || bottom < 4 || right >= width - 4 || top >= height - 4) continue;

                int safe = settings.SpawnRadius + 7;
                if (left <= spawnX + safe && right >= spawnX - safe && bottom <= spawnY + safe && top >= spawnY - safe)
                    continue;

                // Two-cell clearance envelope around footprint keeps shores, dirt plots, roads, and plateaus separated
                bool clear = true;
                for (int y = bottom - 2; y <= top + 2 && clear; y++)
                for (int x = left - 2; x <= right + 2; x++)
                {
                    int at = y * width + x;
                    TerrainType t = terrain[at];
                    if ((t != TerrainType.Grass && t != TerrainType.Flower)
                        || elevation[at] != 0
                        || (roads != null && roads[at])
                        || (bridges != null && bridges[at]))
                    {
                        clear = false;
                        break;
                    }
                }
                if (!clear) continue;

                candidateCells.Clear();
                for (int y = bottom; y <= top; y++)
                for (int x = left; x <= right; x++)
                {
                    if (!fp.Contains(x - left, y - bottom)) continue;
                    int at = y * width + x;
                    elevation[at] = 1;
                    candidateCells.Add(at);
                }

                // Live BFS Rollback Gate: includes south cliff faces! If any lowland tile becomes unreachable, undo immediately.
                if (!IsConnectedLowland(terrain, bridges, roads, elevation, width, height, spawnX, spawnY, settings.BlocksShore, seen, queue))
                {
                    for (int ci = 0; ci < candidateCells.Count; ci++) elevation[candidateCells[ci]] = 0;
                    continue;
                }

                placed++;
            }

            return elevation;
        }

        static bool IsConnectedLowland(
            TerrainType[] terrain,
            bool[] bridges,
            bool[] roads,
            byte[] elevation,
            int width,
            int height,
            int spawnX,
            int spawnY,
            bool blocksShore,
            bool[] seen,
            int[] queue)
        {
            Array.Clear(seen, 0, seen.Length);
            int total = 0;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int at = y * width + x;
                if (elevation[at] != 0
                    || ProceduralWorldMap.IsCliffFace(elevation, width, height, x, y)
                    || !ProceduralWorldMap.CanStandTerrain(terrain, width, height, x, y, blocksShore, bridges, roads))
                {
                    seen[at] = true;
                }
                else
                {
                    total++;
                }
            }

            int start = spawnY * width + spawnX;
            if (seen[start]) return false;

            int head = 0, tail = 1;
            queue[0] = start;
            seen[start] = true;
            while (head < tail)
            {
                int cell = queue[head++];
                int x = cell % width;
                int y = cell / width;
                if (x > 0) Visit(cell - 1, seen, queue, ref tail);
                if (x + 1 < width) Visit(cell + 1, seen, queue, ref tail);
                if (y > 0) Visit(cell - width, seen, queue, ref tail);
                if (y + 1 < height) Visit(cell + width, seen, queue, ref tail);
            }

            return tail == total;
        }

        static void Visit(int at, bool[] seen, int[] queue, ref int tail)
        {
            if (!seen[at])
            {
                seen[at] = true;
                queue[tail++] = at;
            }
        }

        static int FindStarterPlotX(TerrainType[] terrain, bool[] bridges, int width, int height, int side)
        {
            if (side <= 0) return -1;
            for (int y = 1; y + side < height; y++)
            for (int x = 1; x + side < width; x++)
            {
                bool valid = true;
                for (int dy = -1; dy <= side && valid; dy++)
                for (int dx = -1; dx <= side; dx++)
                {
                    int at = (y + dy) * width + x + dx;
                    if (terrain[at] == TerrainType.Water
                        || (bridges != null && bridges[at])
                        || (dx >= 0 && dx < side && dy >= 0 && dy < side && terrain[at] != TerrainType.Dirt))
                    {
                        valid = false;
                        break;
                    }
                }
                if (valid) return x;
            }
            return -1;
        }
    }
}
