using System;

namespace Unity2DGems.ProceduralWorldGen
{
    /// <summary>
    /// Step 4A — Zero-save-field Water Body Classifier (Sea / River / Lake):
    /// Derives semantic water classes purely from the base TerrainType[] array using two zero-GC array-queue BFS passes:
    ///   Pass 1: Flood-fill every 4-connected water component. Enclosed basins (never touching map edges) OR
    ///           substantial southwest corner basins (>= 10% of map area without touching N/E edges) become Lake;
    ///           edge-connected channels become River.
    ///   Pass 2 (EasternCoast only): Seed from the eastern boundary and flood westward up to OceanStartX(y),
    ///           relabeling connected coastal ocean cells as Sea while keeping inland rivers cleanly as River.
    /// </summary>
    public static class WaterBodyClassifier
    {
        public static WaterBodyKind[] Classify(
            TerrainType[] terrain,
            int width,
            int height,
            bool easternCoast,
            int seed)
        {
            if (terrain == null) throw new ArgumentNullException(nameof(terrain));
            if (width <= 0 || height <= 0 || (long)width * height != terrain.Length)
                throw new ArgumentException("Terrain dimensions do not match array length.");

            var kinds = new WaterBodyKind[terrain.Length];
            var queue = new int[terrain.Length];

            // Pass 1: Separate enclosed/corner Lakes from edge-connected Rivers
            for (int start = 0; start < terrain.Length; start++)
            {
                if (terrain[start] != TerrainType.Water || kinds[start] != WaterBodyKind.None) continue;
                int head = 0, tail = 0;
                bool open = false;
                bool northOrEast = false;
                kinds[start] = WaterBodyKind.River;
                queue[tail++] = start;

                while (head < tail)
                {
                    int i = queue[head++];
                    int x = i % width;
                    int y = i / width;
                    open |= (x == 0 || y == 0 || x == width - 1 || y == height - 1);
                    northOrEast |= (x == width - 1 || y == height - 1);

                    if (x > 0) VisitWater(i - 1, terrain, kinds, queue, ref tail);
                    if (x + 1 < width) VisitWater(i + 1, terrain, kinds, queue, ref tail);
                    if (y > 0) VisitWater(i - width, terrain, kinds, queue, ref tail);
                    if (y + 1 < height) VisitWater(i + width, terrain, kinds, queue, ref tail);
                }

                bool southwestLake = start == 0 && !northOrEast && (long)tail * 10L >= terrain.Length;
                if (!open || southwestLake)
                {
                    for (int n = 0; n < tail; n++) kinds[queue[n]] = WaterBodyKind.Lake;
                }
            }

            if (!easternCoast) return kinds;

            // Pass 2: Promote east-boundary ocean cells up to OceanStartX(y) to Sea
            var coast = new int[height];
            int seaHead = 0, seaTail = 0;
            for (int y = 0; y < height; y++)
            {
                coast[y] = EasternCoastGenerator.OceanStartX(seed, width, height, y);
                VisitSea(y * width + width - 1, width, coast, kinds, queue, ref seaTail);
            }

            while (seaHead < seaTail)
            {
                int i = queue[seaHead++];
                int x = i % width;
                int y = i / width;
                if (x > 0) VisitSea(i - 1, width, coast, kinds, queue, ref seaTail);
                if (x + 1 < width) VisitSea(i + 1, width, coast, kinds, queue, ref seaTail);
                if (y > 0) VisitSea(i - width, width, coast, kinds, queue, ref seaTail);
                if (y + 1 < height) VisitSea(i + width, width, coast, kinds, queue, ref seaTail);
            }

            return kinds;
        }

        static void VisitWater(int i, TerrainType[] terrain, WaterBodyKind[] kinds, int[] queue, ref int tail)
        {
            if (terrain[i] != TerrainType.Water || kinds[i] != WaterBodyKind.None) return;
            kinds[i] = WaterBodyKind.River;
            queue[tail++] = i;
        }

        static void VisitSea(int i, int width, int[] coast, WaterBodyKind[] kinds, int[] queue, ref int tail)
        {
            if (kinds[i] != WaterBodyKind.River || i % width < coast[i / width]) return;
            kinds[i] = WaterBodyKind.Sea;
            queue[tail++] = i;
        }
    }
}
