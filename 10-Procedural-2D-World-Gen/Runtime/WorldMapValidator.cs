using System;
using System.Collections.Generic;

namespace Unity2DGems.ProceduralWorldGen
{
    public sealed class MapValidationResult
    {
        readonly int[] _counts;
        public IReadOnlyList<string> Errors { get; }
        public bool IsValid { get { return Errors.Count == 0; } }
        public int WalkableCount { get; }
        public int ReachableCount { get; }

        internal MapValidationResult(List<string> errors, int[] counts, int walkable, int reachable)
        {
            Errors = Array.AsReadOnly(errors.ToArray());
            _counts = counts;
            WalkableCount = walkable;
            ReachableCount = reachable;
        }

        public int Count(TerrainType terrain)
        {
            if (!TerrainRules.IsKnown(terrain)) throw new ArgumentOutOfRangeException(nameof(terrain));
            return _counts[(int)terrain];
        }
    }

    /// <summary>
    /// Step 4B — Strict 5-Point Acceptance Gate before any generated world enters gameplay:
    ///   1. Dimension, ratio, and quota integrity.
    ///   2. Every tile belongs to a registered TerrainType.
    ///   3. Spawn square (2*SpawnRadius+1)^2 is strictly in bounds, flat grass, road-free, and elevation=0.
    ///   4. Raised plateaus never overwrite water, roads, or bridges.
    ///   5. Full 4-neighbor BFS from spawn reaches 100% of standable cells (ReachableCount == WalkableCount).
    /// </summary>
    public static class WorldMapValidator
    {
        public static IReadOnlyList<string> ValidateSettings(WorldGenSettings s)
        {
            var errors = new List<string>();
            if (s == null)
            {
                errors.Add("settings.null: Missing generation settings.");
                return errors.AsReadOnly();
            }

            bool dimensions = s.Width >= WorldGenSettings.MinDimension && s.Width <= WorldGenSettings.MaxDimension
                && s.Height >= WorldGenSettings.MinDimension && s.Height <= WorldGenSettings.MaxDimension
                && (long)s.Width * s.Height <= WorldGenSettings.MaxCells;
            if (!dimensions)
                errors.Add("size.range: Width/Height must be 8..512 and Width*Height <= 262,144.");

            if ((s.Region == WorldRegionPreset.EasternCoast || s.Region == WorldRegionPreset.MirrorLake)
                && (s.Width < 96 || s.Height < 64))
            {
                errors.Add("region.size: EasternCoast and MirrorLake presets require at least 96x64.");
            }

            bool ratios = s.WaterPercent >= 0 && s.WaterPercent <= 100
                && s.FlowerPercent >= 0 && s.FlowerPercent <= 100
                && s.DirtPercent >= 0 && s.DirtPercent <= 100
                && (long)s.WaterPercent + s.FlowerPercent + s.DirtPercent <= 100;
            if (!ratios)
                errors.Add("ratios.range: Non-negative terrain percentages must sum to at most 100.");

            if (s.PatchScale < 2 || s.PatchScale > 64)
                errors.Add("patch.range: PatchScale must be within 2..64.");

            bool radiusOk = s.SpawnRadius >= 2 && s.SpawnRadius <= 16;
            if (!radiusOk)
                errors.Add("spawn.radius: SpawnRadius must be within 2..16 (at least a 5x5 safe square).");

            if (dimensions && radiusOk)
            {
                int side = 2 * s.SpawnRadius + 1;
                if (side > s.Width || side > s.Height)
                    errors.Add("spawn.fit: Safe spawn square does not fit inside map bounds.");
                if (ratios && s.Region == WorldRegionPreset.FrontierIsland && s.TargetCount(TerrainType.Grass) < side * side)
                    errors.Add("spawn.budget: Grass quota is smaller than the protected spawn square.");
            }

            return errors.AsReadOnly();
        }

        public static MapValidationResult Validate(ProceduralWorldMap map)
        {
            var errors = new List<string>();
            var counts = new int[TerrainRules.Count];
            if (map == null)
            {
                errors.Add("map.null: Missing map.");
                return new MapValidationResult(errors, counts, 0, 0);
            }

            errors.AddRange(ValidateSettings(map.Settings));
            if (errors.Count != 0) return new MapValidationResult(errors, counts, 0, 0);

            int w = map.Width;
            int h = map.Height;
            int n = map.CellCount;

            // Check 1 & 2: Terrain validity + Elevation surface isolation
            bool unknown = false;
            bool elevRangeBad = false;
            bool elevSurfaceBad = false;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int idx = y * w + x;
                TerrainType t = map.AtIndex(idx);
                if (!TerrainRules.IsKnown(t)) { unknown = true; continue; }
                counts[(int)t]++;

                byte elev = map.ElevationAtIndex(idx);
                if (elev > 1) elevRangeBad = true;
                if (elev != 0 && (t == TerrainType.Water || map.HasRoad(x, y) || map.HasBridge(x, y)))
                    elevSurfaceBad = true;
            }
            if (unknown) errors.Add("terrain.unknown: Layout contains an unregistered TerrainType.");
            if (elevRangeBad) errors.Add("elevation.range: Elevation must be 0 (lowland) or 1 (plateau).");
            if (elevSurfaceBad) errors.Add("elevation.surface: Raised plateaus cannot cover water, roads, or bridges.");

            // Exact quota check for FrontierIsland preset
            if (map.Settings.Region == WorldRegionPreset.FrontierIsland)
            {
                for (int ti = 0; ti < counts.Length; ti++)
                {
                    TerrainType tt = (TerrainType)ti;
                    if (counts[ti] != map.Settings.TargetCount(tt))
                        errors.Add("quota.mismatch: " + TerrainRules.Key(tt));
                }
            }

            // Check 3: Protected spawn safe square
            bool spawnInBounds = map.InBounds(map.SpawnX, map.SpawnY);
            if (!spawnInBounds) errors.Add("spawn.bounds: Spawn cell is outside map bounds.");
            if (map.Settings.Region == WorldRegionPreset.FrontierIsland
                && (map.SpawnX != (w - 1) / 2 || map.SpawnY != (h - 1) / 2))
            {
                errors.Add("spawn.center: FrontierIsland preset requires centered spawn.");
            }

            int r = map.Settings.SpawnRadius;
            bool safe = spawnInBounds;
            if (spawnInBounds)
            {
                for (int y = map.SpawnY - r; y <= map.SpawnY + r && safe; y++)
                for (int x = map.SpawnX - r; x <= map.SpawnX + r; x++)
                {
                    if (!map.InBounds(x, y)
                        || map.At(x, y) != TerrainType.Grass
                        || map.HasRoad(x, y)
                        || map.ElevationAt(x, y) != 0)
                    {
                        safe = false;
                        break;
                    }
                }
            }
            if (!safe) errors.Add("spawn.unsafe: Entire spawn safe square must be flat, unobstructed grass.");

            // Check 5: 100% 4-neighbor walkability connectivity from spawn
            var standable = new bool[n];
            int walkable = 0;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (map.CanStand(x, y))
                {
                    standable[y * w + x] = true;
                    walkable++;
                }
            }

            int reachable = 0;
            if (spawnInBounds && standable[map.SpawnY * w + map.SpawnX])
            {
                var visited = new bool[n];
                var queue = new int[n];
                int head = 0, tail = 0;
                int start = map.SpawnY * w + map.SpawnX;
                visited[start] = true;
                queue[tail++] = start;

                while (head < tail)
                {
                    int cell = queue[head++];
                    reachable++;
                    int x = cell % w;
                    int y = cell / w;
                    if (x > 0) Visit(cell - 1, standable, visited, queue, ref tail);
                    if (x + 1 < w) Visit(cell + 1, standable, visited, queue, ref tail);
                    if (y > 0) Visit(cell - w, standable, visited, queue, ref tail);
                    if (y + 1 < h) Visit(cell + w, standable, visited, queue, ref tail);
                }
            }

            if (reachable != walkable)
                errors.Add("walkable.disconnected: Reachable (" + reachable + ") != Walkable (" + walkable + ").");

            return new MapValidationResult(errors, counts, walkable, reachable);
        }

        static void Visit(int cell, bool[] standable, bool[] visited, int[] queue, ref int tail)
        {
            if (visited[cell] || !standable[cell]) return;
            visited[cell] = true;
            queue[tail++] = cell;
        }
    }
}
