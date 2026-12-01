using System;

namespace Unity2DGems.ProceduralWorldGen
{
    /// <summary>
    /// Step 1 — Eliminates Perlin-threshold dead islands and cross-platform float drift.
    /// Uses pure integer avalanche-hash lattice noise + a binary max-heap priority frontier
    /// growing strictly outward from the centered safe spawn square:
    ///   - Guaranteed 100% 4-connected landmass by mathematical induction (0 isolated islands).
    ///   - Exact terrain quotas via deterministic index-tie-broken sorting.
    ///   - O(N log N) time, bounded local buffers, zero global RNG, thread-safe.
    /// </summary>
    public static class FrontierIslandGenerator
    {
        public static ProceduralWorldMap Generate(WorldGenSettings settings)
        {
            var errors = WorldMapValidator.ValidateSettings(settings);
            if (errors.Count != 0) throw new ArgumentException(string.Join("\n", errors), nameof(settings));

            int w = settings.Width;
            int h = settings.Height;
            int n = w * h;
            int sx = (w - 1) / 2;
            int sy = (h - 1) / 2;
            int r = settings.SpawnRadius;

            var terrain = new TerrainType[n];
            var states = new byte[n]; // 0 = unseen, 1 = queued in frontier, 2 = grown land
            var scores = new int[n];

            for (int i = 0; i < n; i++)
            {
                terrain[i] = TerrainType.Grass;
                scores[i] = DeterministicHash.IntLatticeNoise(i % w, i / w, settings.PatchScale, settings.Seed, 0);
            }

            var frontier = new MaxFrontierHeap(n, scores);
            int land = 0;

            for (int y = sy - r; y <= sy + r; y++)
            for (int x = sx - r; x <= sx + r; x++)
            {
                states[y * w + x] = 2;
                land++;
            }

            for (int y = sy - r; y <= sy + r; y++)
            for (int x = sx - r; x <= sx + r; x++)
                QueueNeighbours(y * w + x, w, h, states, frontier);

            int targetLand = n - settings.TargetCount(TerrainType.Water);
            while (land < targetLand)
            {
                if (frontier.Count == 0)
                    throw new InvalidOperationException("Connected frontier unexpectedly exhausted.");
                int cell = frontier.Pop();
                states[cell] = 2;
                land++;
                QueueNeighbours(cell, w, h, states, frontier);
            }

            int safeCells = (2 * r + 1) * (2 * r + 1);
            var blocked = new int[n - land];
            var soil = new int[land - safeCells];
            int bi = 0;
            int si = 0;

            for (int i = 0; i < n; i++)
            {
                int x = i % w;
                int y = i / w;
                if (states[i] != 2)
                {
                    blocked[bi++] = i;
                    scores[i] = DeterministicHash.IntLatticeNoise(x, y, settings.PatchScale, settings.Seed, 1);
                }
                else if (x < sx - r || x > sx + r || y < sy - r || y > sy + r)
                {
                    soil[si++] = i;
                    scores[i] = DeterministicHash.IntLatticeNoise(x, y, settings.PatchScale, settings.Seed, 2);
                }
            }

            // Explicit index tie-breaks avoid any dependence on Array.Sort stability across .NET versions.
            Comparison<int> rank = (a, b) =>
            {
                int c = scores[b].CompareTo(scores[a]);
                return c == 0 ? a.CompareTo(b) : c;
            };
            Array.Sort(blocked, rank);
            Array.Sort(soil, rank);

            int dirt = settings.TargetCount(TerrainType.Dirt);
            int flower = settings.TargetCount(TerrainType.Flower);

            for (int i = 0; i < blocked.Length; i++)
                terrain[blocked[i]] = TerrainType.Water;

            for (int i = 0; i < soil.Length; i++)
            {
                terrain[soil[i]] = i < dirt
                    ? TerrainType.Dirt
                    : i < dirt + flower ? TerrainType.Flower : TerrainType.Grass;
            }

            var map = new ProceduralWorldMap(settings, sx, sy, terrain);
            var validation = WorldMapValidator.Validate(map);
            if (!validation.IsValid)
                throw new InvalidOperationException(string.Join("\n", validation.Errors));
            return map;
        }

        static void QueueNeighbours(int cell, int w, int h, byte[] states, MaxFrontierHeap frontier)
        {
            int x = cell % w;
            int y = cell / w;
            if (x > 0) Queue(cell - 1, states, frontier);
            if (x + 1 < w) Queue(cell + 1, states, frontier);
            if (y > 0) Queue(cell - w, states, frontier);
            if (y + 1 < h) Queue(cell + w, states, frontier);
        }

        static void Queue(int cell, byte[] states, MaxFrontierHeap frontier)
        {
            if (states[cell] != 0) return;
            states[cell] = 1;
            frontier.Push(cell);
        }

        sealed class MaxFrontierHeap
        {
            readonly int[] _cells;
            readonly int[] _scores;
            int _count;

            public int Count { get { return _count; } }

            public MaxFrontierHeap(int capacity, int[] scores)
            {
                _cells = new int[capacity];
                _scores = scores;
            }

            bool Before(int a, int b)
            {
                return _scores[a] > _scores[b] || (_scores[a] == _scores[b] && a < b);
            }

            public void Push(int cell)
            {
                int i = _count++;
                while (i > 0)
                {
                    int p = (i - 1) / 2;
                    if (!Before(cell, _cells[p])) break;
                    _cells[i] = _cells[p];
                    i = p;
                }
                _cells[i] = cell;
            }

            public int Pop()
            {
                int result = _cells[0];
                int last = _cells[--_count];
                int i = 0;
                while (i * 2 + 1 < _count)
                {
                    int child = i * 2 + 1;
                    if (child + 1 < _count && Before(_cells[child + 1], _cells[child])) child++;
                    if (!Before(_cells[child], last)) break;
                    _cells[i] = _cells[child];
                    i = child;
                }
                _cells[i] = last;
                return result;
            }
        }
    }
}
