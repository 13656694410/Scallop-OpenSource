namespace Unity2DGems.Common
{
    /// <summary>
    /// Universal surface kind used by dual-grid terrain, shoreline clipping, and sand/cliff contact rules.
    /// Map your own game's tile enum or tilemap data onto these generic categories via <see cref="IGrid2D"/>.
    /// </summary>
    public enum SurfaceKind : byte
    {
        Other = 0,
        Grass = 1,
        Dirt = 2,
        Sand = 3,
        Water = 4,
        CliffFace = 5
    }

    /// <summary>
    /// Minimal read-only 2D logical map interface.
    /// Implement this adapter over your own array, Tilemap, or ECS buffer to drive Dual-Grid,
    /// Floor Transitions, and Shoreline/Cliff shaders without coupling game business logic.
    /// </summary>
    public interface IGrid2D
    {
        int Width { get; }
        int Height { get; }

        bool InBounds(int x, int y);

        /// <summary>Underlying natural terrain category at logical cell (x, y).</summary>
        SurfaceKind GetSurface(int x, int y);

        /// <summary>Discrete plateau/terrace elevation level (0 = sea/base level).</summary>
        byte GetElevation(int x, int y);

        /// <summary>
        /// Laid floor material ID at logical cell (x, y).
        /// Return 0 when unpaved (natural ground exposed), or 1..N for paved floor styles.
        /// </summary>
        int GetFloorMaterialId(int x, int y);
    }

    /// <summary>
    /// Simple flat-array implementation of <see cref="IGrid2D"/> ready for quick prototyping or testing.
    /// </summary>
    public sealed class ArrayGrid2D : IGrid2D
    {
        public int Width { get; }
        public int Height { get; }

        public readonly SurfaceKind[] Surfaces;
        public readonly byte[] Elevations;
        public readonly int[] FloorMaterials;

        public ArrayGrid2D(int width, int height)
        {
            Width = width;
            Height = height;
            int len = width * height;
            Surfaces = new SurfaceKind[len];
            Elevations = new byte[len];
            FloorMaterials = new int[len];
        }

        public bool InBounds(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height;

        public int Index(int x, int y) => y * Width + x;

        public SurfaceKind GetSurface(int x, int y) => InBounds(x, y) ? Surfaces[y * Width + x] : SurfaceKind.Other;

        public byte GetElevation(int x, int y) => InBounds(x, y) ? Elevations[y * Width + x] : (byte)0;

        public int GetFloorMaterialId(int x, int y) => InBounds(x, y) ? FloorMaterials[y * Width + x] : 0;
    }
}
