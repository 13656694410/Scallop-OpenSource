using System;

namespace Unity2DGems.ProceduralWorldGen
{
    /// <summary>
    /// Step 2B — Mirror Lake basin ecological carving:
    ///   1. Polar-harmonic southwest mega-lake: r(theta) = 1 + 0.055*sin(3*theta + p1) + 0.035*cos(5*theta + p2).
    ///   2. Shore-hugging safe spawn square paired with an adjacent N-S highway on the lake's eastern bank.
    ///   3. Inland ponds separated by a strict +-4 cell dry-land margin to guarantee 100% walking connectivity.
    ///   4. Organic polar soil patches, water-safe starter dirt plot, and optional BFS-guarded raised plateaus.
    /// </summary>
    public static class MirrorLakeGenerator
    {
        public static ProceduralWorldMap Generate(WorldGenSettings s)
        {
            var errors = WorldMapValidator.ValidateSettings(s);
            if (errors.Count != 0) throw new ArgumentException(string.Join("\n", errors), nameof(s));
            if (s.Width < 96 || s.Height < 64)
                throw new ArgumentException("MirrorLake preset requires at least 96x64 cells.", nameof(s));

            int w = s.Width;
            int h = s.Height;
            var terrain = new TerrainType[w * h];
            var roads = new bool[terrain.Length];

            // 1. Southwest Polar-Harmonic Mega-Lake
            double phase1 = DeterministicHash.Unit(s.Seed, 0, 0, 801) * Math.PI * 2.0;
            double phase2 = DeterministicHash.Unit(s.Seed, 0, 0, 802) * Math.PI * 2.0;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double dx = (x - w * 0.025) / (w * 0.64);
                double dy = (y - h * 0.025) / (h * 0.54);
                double angle = Math.Atan2(dy, dx);
                double shore = 1.0 + 0.055 * Math.Sin(angle * 3.0 + phase1) + 0.035 * Math.Cos(angle * 5.0 + phase2);
                terrain[y * w + x] = dx * dx + dy * dy < shore * shore ? TerrainType.Water : TerrainType.Grass;
            }

            // 2. Shore-hugging roadside spawn + N-S Highway
            int sx, sy, roadLeft;
            PlaceShoreStart(s, terrain, out sx, out sy, out roadLeft);
            if (s.GenerateRoad)
            {
                for (int y = 0; y < h; y++)
                for (int x = roadLeft; x < roadLeft + s.RoadWidth; x++)
                    roads[y * w + x] = true;
            }

            // 3. Inland ponds with +-4 cell dry-margin isolation (zero connectivity pinch-points)
            AddPonds(s, terrain, sx, sy, roadLeft);

            // 4. Organic soil patches & nearest water-safe starter dirt plot
            AddSoilPatches(s, terrain, roads, sx, sy);
            AddStarterPlot(s, terrain, roads, sx, sy);

            // 5. Optional BFS-guarded raised plateaus
            byte[] elevation = s.GeneratePlateaus
                ? RoadAndPlateauBuilder.BuildPlateaus(s, terrain, null, roads, sx, sy)
                : new byte[terrain.Length];

            // 6. Zero-save Water Classification + 5-Point Acceptance Gate
            WaterBodyKind[] waterKinds = WaterBodyClassifier.Classify(terrain, w, h, easternCoast: false, seed: s.Seed);
            var map = new ProceduralWorldMap(s, sx, sy, terrain, null, roads, elevation, waterKinds);
            var check = WorldMapValidator.Validate(map);
            if (!check.IsValid)
                throw new InvalidOperationException(string.Join("\n", check.Errors));
            return map;
        }

        static void PlaceShoreStart(WorldGenSettings s, TerrainType[] a, out int sx, out int sy, out int left)
        {
            int w = s.Width;
            int h = s.Height;
            int r = s.SpawnRadius;
            sx = sy = left = -1;
            double best = double.MaxValue;

            var shore = new int[h];
            for (int y = 0; y < h; y++)
            {
                shore[y] = -1;
                for (int x = 0; x < w; x++)
                    if (a[y * w + x] == TerrainType.Water) shore[y] = x;
            }

            for (int y = r + 1; y < h - r - 1; y++)
            {
                int bank = -1;
                for (int yy = y - r - 1; yy <= y + r + 1; yy++) bank = Math.Max(bank, shore[yy]);
                if (bank < 0) continue;

                int x = bank + r + 2;
                int road = x + r + 2;
                if (road < w * 0.60 || road + s.RoadWidth >= w - 1) continue;

                double score = Math.Abs(road - w * 0.68) + 0.35 * Math.Abs(y - h * 0.26);
                if (score >= best) continue;
                best = score;
                sx = x;
                sy = y;
                left = road;
            }

            if (sx < 0)
                throw new InvalidOperationException("No safe roadside spawn fits along the main lake shore.");
        }

        static void AddPonds(WorldGenSettings s, TerrainType[] a, int sx, int sy, int roadLeft)
        {
            int w = s.Width;
            int h = s.Height;
            int count = Math.Max(3, Math.Min(8, 3 + w * h / 24000));

            for (int p = 0; p < count; p++)
            for (int attempt = 0; attempt < 128 + w * h; attempt++)
            {
                double scale = Math.Min(w, h);
                double rx = Math.Max(2.0, scale * (0.018 + 0.015 * DeterministicHash.Unit(s.Seed, p, attempt, 811)));
                double ry = Math.Max(2.0, scale * (0.016 + 0.014 * DeterministicHash.Unit(s.Seed, p, attempt, 812)));
                double u = DeterministicHash.Unit(s.Seed, p, attempt, 813);
                double v = DeterministicHash.Unit(s.Seed, p, attempt, 814);
                double cx = w * (0.12 + 0.76 * u);
                double cy = h * (0.12 + 0.76 * v);

                if (attempt < 64 && p % 3 == 0)
                {
                    cx = w * (0.12 + 0.42 * u);
                    cy = h * (0.62 + 0.26 * v);
                }
                if (attempt < 64 && p % 3 == 1)
                {
                    cx = roadLeft + s.RoadWidth + rx + 5.0 + u * (w - roadLeft - s.RoadWidth - 2.0 * rx - 10.0);
                }

                if (attempt >= 128)
                {
                    int cell = (attempt - 128 + (int)(DeterministicHash.HashUInt(s.Seed, p, 0, 816) % (uint)(w * h))) % (w * h);
                    cx = cell % w;
                    cy = cell / w;
                    rx = ry = 1.7;
                }

                int x0 = attempt >= 128 ? (int)cx - 1 : (int)Math.Floor(cx - rx * 1.17);
                int x1 = attempt >= 128 ? (int)cx + 1 : (int)Math.Ceiling(cx + rx * 1.17);
                int y0 = attempt >= 128 ? (int)cy - 1 : (int)Math.Floor(cy - ry * 1.17);
                int y1 = attempt >= 128 ? (int)cy + 1 : (int)Math.Ceiling(cy + ry * 1.17);
                int margin = attempt >= 128 ? 2 : 4;
                int rim = Math.Max(3, margin);

                if (x0 < rim || x1 >= w - rim || y0 < rim || y1 >= h - rim) continue;
                if (s.GenerateRoad && x0 <= roadLeft + s.RoadWidth + margin - 2 && x1 >= roadLeft - margin + 1) continue;

                int sr = s.SpawnRadius + margin - 1;
                if (x0 <= sx + sr && x1 >= sx - sr && y0 <= sy + sr && y1 >= sy - sr) continue;

                // Enforce broad +-4 dry-land corridor around every pond to keep the shore-blocked graph connected
                bool clear = true;
                for (int y = Math.Max(0, y0 - 4); y <= Math.Min(h - 1, y1 + 4) && clear; y++)
                for (int x = Math.Max(0, x0 - 4); x <= Math.Min(w - 1, x1 + 4); x++)
                    if (a[y * w + x] == TerrainType.Water) { clear = false; break; }
                if (!clear) continue;

                double phase = DeterministicHash.Unit(s.Seed, p, attempt, 815) * Math.PI * 2.0;
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    double dx = (x - cx) / rx;
                    double dy = (y - cy) / ry;
                    double angle = Math.Atan2(dy, dx);
                    double edge = 1.0 + 0.10 * Math.Sin(angle * 3.0 + phase) + 0.06 * Math.Cos(angle * 5.0 - phase);
                    if (dx * dx + dy * dy < edge * edge) a[y * w + x] = TerrainType.Water;
                }
                break;
            }
        }

        static void AddSoilPatches(WorldGenSettings s, TerrainType[] a, bool[] roads, int sx, int sy)
        {
            int w = s.Width;
            int h = s.Height;
            int patchCount = Math.Max(8, w * h / 4000);
            for (int p = 0; p < patchCount; p++)
            {
                double cx = w * (0.06 + 0.88 * DeterministicHash.Unit(s.Seed, p, 0, 803));
                double cy = h * (0.06 + 0.88 * DeterministicHash.Unit(s.Seed, p, 0, 804));
                double rx = Math.Max(2.5, w * (0.012 + 0.023 * DeterministicHash.Unit(s.Seed, p, 0, 805)));
                double ry = Math.Max(2.5, h * (0.012 + 0.023 * DeterministicHash.Unit(s.Seed, p, 0, 806)));
                double phase = DeterministicHash.Unit(s.Seed, p, 0, 807) * Math.PI * 2.0;

                int y0 = Math.Max(2, (int)(cy - ry * 1.2));
                int y1 = Math.Min(h - 3, (int)(cy + ry * 1.2));
                int x0 = Math.Max(2, (int)(cx - rx * 1.2));
                int x1 = Math.Min(w - 3, (int)(cx + rx * 1.2));
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    double dx = (x - cx) / rx;
                    double dy = (y - cy) / ry;
                    double angle = Math.Atan2(dy, dx);
                    double edge = 1.0 + 0.12 * Math.Sin(angle * 3.0 + phase) + 0.08 * Math.Cos(angle * 5.0 - phase);
                    if (dx * dx + dy * dy < edge * edge && !roads[y * w + x]
                        && (Math.Abs(x - sx) > s.SpawnRadius + 2 || Math.Abs(y - sy) > s.SpawnRadius + 2)
                        && !NearWater(a, w, h, x, y))
                    {
                        a[y * w + x] = TerrainType.Dirt;
                    }
                }
            }
        }

        static void AddStarterPlot(WorldGenSettings s, TerrainType[] a, bool[] roads, int sx, int sy)
        {
            if (s.StarterPlotSize <= 0) return;
            int w = s.Width;
            int h = s.Height;
            int side = s.StarterPlotSize;
            int r = s.SpawnRadius;
            int fx = -1, fy = -1, best = int.MaxValue;

            for (int y = 2; y + side < h - 1; y++)
            for (int x = 2; x + side < w - 1; x++)
            {
                if (x <= sx + r + 1 && x + side >= sx - r && y <= sy + r + 1 && y + side >= sy - r) continue;
                int score = Math.Abs(x + side / 2 - sx) + Math.Abs(y + side / 2 - sy);
                if (score >= best) continue;

                bool safe = true;
                for (int yy = y; yy < y + side && safe; yy++)
                for (int xx = x; xx < x + side; xx++)
                {
                    if (roads[yy * w + xx] || NearWater(a, w, h, xx, yy)) { safe = false; break; }
                }
                if (safe) { fx = x; fy = y; best = score; }
            }

            if (fx < 0) return;
            for (int y = fy; y < fy + side; y++)
            for (int x = fx; x < fx + side; x++)
                a[y * w + x] = TerrainType.Dirt;
        }

        static bool NearWater(TerrainType[] a, int w, int h, int x, int y)
        {
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx;
                int ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < w && ny < h && a[ny * w + nx] == TerrainType.Water)
                    return true;
            }
            return false;
        }
    }
}
