using System;
using System.Collections.Generic;

namespace Unity2DGems.ProceduralWorldGen
{
    /// <summary>
    /// Step 2A — Layered Eastern Coast ecological carving:
    ///   1. Low-frequency multi-wave east coastline (ocean on east, land on west).
    ///   2. West-to-east widening main river with estuary flare + 0..2 natural tributaries.
    ///   3. Sandy beaches strictly along the ocean shore (inland rivers retain grassy banks).
    ///   4. Twin permanent bridges auto-scanned across river banks with +-2 cell safe landing approaches.
    ///   5. Spawn-anchored BFS flood culling that converts any tiny isolated land fragments to water.
    ///   6. Optional N-S highway scoring + BFS-guarded raised plateaus.
    /// </summary>
    public static class EasternCoastGenerator
    {
        /// <summary>
        /// Deterministic east ocean shoreline X coordinate for row <paramref name="y"/>.
        /// Shared with <see cref="WaterBodyClassifier"/> to split Sea from River at the river mouth.
        /// </summary>
        public static int OceanStartX(int seed, int width, int height, int y)
        {
            return (int)(width * (0.82
                + 0.025 * DeterministicHash.Wave(seed, y / (height * 0.32), 11)
                + 0.012 * DeterministicHash.Wave(seed, y / (height * 0.12), 12)));
        }

        public static ProceduralWorldMap Generate(WorldGenSettings s)
        {
            var errors = WorldMapValidator.ValidateSettings(s);
            if (errors.Count != 0) throw new ArgumentException(string.Join("\n", errors), nameof(s));
            if (s.Width < 96 || s.Height < 64)
                throw new ArgumentException("EasternCoast preset requires at least 96x64 cells.", nameof(s));

            int w = s.Width;
            int h = s.Height;
            var a = new TerrainType[w * h];
            var coast = new int[h];
            var bridges = new bool[a.Length];

            // 1. East Ocean Coastline
            for (int y = 0; y < h; y++)
            {
                coast[y] = OceanStartX(s.Seed, w, h, y);
                for (int x = 0; x < w; x++)
                    a[y * w + x] = x >= coast[y] ? TerrainType.Water : TerrainType.Grass;
            }

            // 2. West-to-East Widening Main River + Estuary Flare
            double riverMid = h * (0.48 + 0.06 * DeterministicHash.Unit(s.Seed, 0, 0, 20));
            double phase = DeterministicHash.Unit(s.Seed, 0, 0, 23) * Math.PI * 2.0;
            Func<int, double> riverY = x =>
                riverMid
                + h * 0.07 * Math.Sin(x / (w * 0.50) * Math.PI * 2.0 + phase)
                + h * 0.025 * DeterministicHash.Wave(s.Seed, x / (w * 0.24), 21);

            double scale = Math.Min(w / 384.0, h / 256.0);
            for (int x = 0; x < w; x++)
            {
                double t = Math.Min(1.0, x / (w * 0.82));
                double radius = Math.Max(1.5, (3.0 + 3.0 * t + (t > 0.75 ? 6.0 * (t - 0.75) / 0.25 : 0.0)) * scale);
                CarveDisc(a, w, h, x, riverY(x), radius, radius);
            }

            // 3. Natural River Tributaries (0..2)
            int branches = (int)(DeterministicHash.Unit(s.Seed, 1, 0, 22) * 3.0);
            for (int b = 0; b < branches; b++)
            {
                double join = w * (0.34 + b * 0.13);
                double start = join - w * 0.13;
                double ey = riverY((int)join);
                double branchY = ey + (b == 0 ? -1.0 : 1.0) * h * 0.20;
                int steps = (int)(h * 0.5);
                for (int k = 0; k <= steps; k++)
                {
                    double t = k / (double)steps;
                    double bx = start + (join - start) * t + w * 0.013 * Math.Sin(t * Math.PI);
                    double by = branchY + (ey - branchY) * t;
                    double r = Math.Max(1.1, (1.5 + 1.2 * t) * scale);
                    CarveDisc(a, w, h, bx, by, r, r);
                }
            }

            // Optional enclosed inland pond in northwest quadrant
            if (DeterministicHash.Unit(s.Seed, 0, 0, 24) > 0.48)
            {
                CarveDisc(a, w, h,
                    w * (0.26 + 0.10 * DeterministicHash.Unit(s.Seed, 1, 0, 24)),
                    h * 0.82,
                    Math.Max(2.0, w * 0.025),
                    Math.Max(2.0, h * 0.021));
            }

            // 4. Sandy Beaches strictly along the ocean coast (inland rivers retain grass banks)
            for (int y = 0; y < h; y++)
            {
                if (DeterministicHash.Wave(s.Seed, y / (h * 0.18), 30) < -0.42) continue;
                int bw = Math.Max(2, (int)((5.0 + 5.0 * DeterministicHash.Unit(s.Seed, y / 16, 0, 31)) * scale));
                for (int x = coast[y] - bw; x < coast[y]; x++)
                    if (x >= 0 && a[y * w + x] == TerrainType.Grass) a[y * w + x] = TerrainType.Sand;
            }

            // 5. Locate naturally dry inland spawn square (zero forced terrain carving)
            int sx = (int)(w * 0.16);
            int sy = (int)(h * 0.20);
            int safe = s.SpawnRadius + Math.Max(5, (int)(12.0 * scale));
            bool found = false;
            for (int y = safe; y < h - safe && !found; y++)
            for (int x = safe; x < w / 3 && !found; x++)
            {
                if (x < (int)(w * 0.12) || y < (int)(h * 0.15)) continue;
                bool ok = true;
                for (int dy = -safe; dy <= safe && ok; dy++)
                for (int dx = -safe; dx <= safe; dx++)
                {
                    if (a[(y + dy) * w + x + dx] != TerrainType.Grass) { ok = false; break; }
                }
                if (ok) { sx = x; sy = y; found = true; }
            }
            if (!found) throw new InvalidOperationException("Could not find a dry inland spawn area for this seed.");

            // 6. Auto-scan two permanent bridges across the river with +-2 cell safe landing approaches
            AddBridge(a, bridges, w, h, (int)(w * 0.22), riverY, scale, s.BlocksShore);
            AddBridge(a, bridges, w, h, (int)(w * 0.57), riverY, scale, s.BlocksShore);

            // 7. Organic dirt & flower patches + starter flat dirt zone near spawn
            var land = new List<int>();
            int landCount = 0;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                if (a[idx] != TerrainType.Water) landCount++;
                if (a[idx] == TerrainType.Grass && Clear(a, w, h, x, y, 2)
                    && !(Math.Abs(x - sx) <= s.SpawnRadius && Math.Abs(y - sy) <= s.SpawnRadius))
                    land.Add(idx);
            }

            var scores = new double[a.Length];
            for (int li = 0; li < land.Count; li++)
            {
                int idx = land[li];
                scores[idx] = 0.75 * DeterministicHash.ValueNoise2D(s.Seed, (idx % w) / (8.0 * scale), (idx / w) / (8.0 * scale), 40)
                    + 0.25 * DeterministicHash.ValueNoise2D(s.Seed, (idx % w) / (3.0 * scale), (idx / w) / (3.0 * scale), 41);
            }
            land.Sort((l, r) =>
            {
                int c = scores[r].CompareTo(scores[l]);
                return c != 0 ? c : l.CompareTo(r);
            });

            int dirtQuota = Math.Min(land.Count, (int)(landCount * 0.14));
            for (int i = 0; i < dirtQuota; i++) a[land[i]] = TerrainType.Dirt;

            for (int y = 2; y < h - 2; y++)
            for (int x = 2; x < w - 2; x++)
            {
                if (a[y * w + x] == TerrainType.Grass
                    && !(Math.Abs(x - sx) <= safe && Math.Abs(y - sy) <= safe)
                    && DeterministicHash.ValueNoise2D(s.Seed, x / (5.0 * scale), y / (5.0 * scale), 50) > 0.90
                    && Clear(a, w, h, x, y, 1, true))
                {
                    a[y * w + x] = TerrainType.Flower;
                }
            }

            int plotSide = Math.Max(3, (int)(Math.Max(s.StarterPlotSize, 12) * scale));
            int fx = sx + s.SpawnRadius + 2;
            int fy = sy - plotSide / 2;
            for (int y = fy; y < fy + plotSide; y++)
            for (int x = fx; x < fx + plotSide; x++)
                if (Clear(a, w, h, x, y, 1)) a[y * w + x] = TerrainType.Dirt;

            for (int y = sy - s.SpawnRadius; y <= sy + s.SpawnRadius; y++)
            for (int x = sx - s.SpawnRadius; x <= sx + s.SpawnRadius; x++)
                a[y * w + x] = TerrainType.Grass;

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (a[y * w + x] == TerrainType.Flower && !Clear(a, w, h, x, y, 1, true))
                    a[y * w + x] = TerrainType.Grass;

            // 8. BFS Flood Culling: any tiny isolated land fragment unreachable from spawn is submerged cleanly
            var reached = new bool[a.Length];
            var queue = new int[a.Length];
            int head = 0, tail = 0;
            int startCell = sy * w + sx;
            queue[tail++] = startCell;
            reached[startCell] = true;
            while (head < tail)
            {
                int at = queue[head++];
                int x = at % w;
                int y = at / w;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0);
                    int ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (!ProceduralWorldMap.CanStandTerrain(a, w, h, nx, ny, s.BlocksShore, bridges)) continue;
                    int next = ny * w + nx;
                    if (reached[next]) continue;
                    reached[next] = true;
                    queue[tail++] = next;
                }
            }

            var isolated = new List<int>();
            for (int i = 0; i < a.Length; i++)
                if (!reached[i] && ProceduralWorldMap.CanStandTerrain(a, w, h, i % w, i / w, s.BlocksShore, bridges))
                    isolated.Add(i);
            for (int i = 0; i < isolated.Count; i++) a[isolated[i]] = TerrainType.Water;

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                TerrainType cur = a[y * w + x];
                if ((cur == TerrainType.Dirt || cur == TerrainType.Flower) && !Clear(a, w, h, x, y, 1, cur == TerrainType.Flower))
                    a[y * w + x] = TerrainType.Grass;
            }

            // 9. Optional Step 3: Optimal N-S Highway + BFS-Guarded Raised Plateaus
            bool[] roads = s.GenerateRoad
                ? RoadAndPlateauBuilder.BuildHighway(s, a, bridges, sx, sy, preferredXFraction: 0.40)
                : new bool[a.Length];

            byte[] elevation = s.GeneratePlateaus
                ? RoadAndPlateauBuilder.BuildPlateaus(s, a, bridges, roads, sx, sy)
                : new byte[a.Length];

            // 10. Step 4A & 4B: Zero-save Water Body Classification + 5-Point Acceptance Gate
            WaterBodyKind[] waterKinds = WaterBodyClassifier.Classify(a, w, h, easternCoast: true, seed: s.Seed);
            var map = new ProceduralWorldMap(s, sx, sy, a, bridges, roads, elevation, waterKinds);
            var check = WorldMapValidator.Validate(map);
            if (!check.IsValid)
                throw new InvalidOperationException(string.Join("\n", check.Errors));
            return map;
        }

        static void AddBridge(
            TerrainType[] a,
            bool[] bridges,
            int w,
            int h,
            int target,
            Func<int, double> riverY,
            double scale,
            bool blocksShore)
        {
            int reach = Math.Max(8, (int)(w * 0.06));
            for (int offset = 0; offset <= reach; offset++)
            for (int sign = 0; sign < (offset == 0 ? 1 : 2); sign++)
            {
                int x = target + offset * (sign == 0 ? 1 : -1);
                int center = (int)Math.Round(riverY(x));
                if (x < 3 || x >= w - 3 || center < 3 || center >= h - 3 || a[center * w + x] != TerrainType.Water) continue;

                int low = center;
                int high = center;
                while (low > 2 && WaterInRow(a, w, x, low - 1)) low--;
                while (high < h - 3 && WaterInRow(a, w, x, high + 1)) high++;

                // Extend approaches +-2 cells onto dry land so players never step directly into blocked shore banks
                low -= 2;
                high += 2;
                if (low < 2 || high >= h - 2 || high - low > Math.Max(12, (int)(36.0 * scale))) continue;

                bool safe = true;
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!ProceduralWorldMap.CanStandTerrain(a, w, h, x + dx, low - 1, blocksShore) ||
                        !ProceduralWorldMap.CanStandTerrain(a, w, h, x + dx, high + 1, blocksShore))
                    {
                        safe = false;
                        break;
                    }
                }
                if (!safe) continue;

                for (int y = low; y <= high; y++) bridges[y * w + x] = true;
                return;
            }

            throw new InvalidOperationException("Unable to locate a safe river crossing for bridge placement.");
        }

        static bool WaterInRow(TerrainType[] a, int w, int x, int y)
        {
            return a[y * w + x - 1] == TerrainType.Water
                || a[y * w + x] == TerrainType.Water
                || a[y * w + x + 1] == TerrainType.Water;
        }

        static bool Clear(TerrainType[] a, int w, int h, int x, int y, int radius, bool flower = false)
        {
            if (x - radius < 0 || y - radius < 0 || x + radius >= w || y + radius >= h) return false;
            for (int dy = -radius; dy <= radius; dy++)
            for (int dx = -radius; dx <= radius; dx++)
            {
                TerrainType t = a[(y + dy) * w + x + dx];
                if (t == TerrainType.Water || t == TerrainType.Sand || (flower && t == TerrainType.Dirt))
                    return false;
            }
            return true;
        }

        static void CarveDisc(TerrainType[] a, int w, int h, double cx, double cy, double rx, double ry)
        {
            int y0 = Math.Max(0, (int)Math.Floor(cy - ry));
            int y1 = Math.Min(h - 1, (int)Math.Ceiling(cy + ry));
            int x0 = Math.Max(0, (int)Math.Floor(cx - rx));
            int x1 = Math.Min(w - 1, (int)Math.Ceiling(cx + rx));
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                double dx = (x - cx) / rx;
                double dy = (y - cy) / ry;
                if (dx * dx + dy * dy <= 1.0) a[y * w + x] = TerrainType.Water;
            }
        }
    }
}
