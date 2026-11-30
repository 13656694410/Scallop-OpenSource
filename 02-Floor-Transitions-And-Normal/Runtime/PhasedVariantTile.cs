using UnityEngine;
using UnityEngine.Tilemaps;

namespace Unity2DGems.FloorTransitions
{
    /// <summary>
    /// Seamless 2D floor variant tile:
    /// 1) 16-sprite continuous patterns lock onto a 4x4 world phase so running-bond seams never break.
    /// 2) Independent wear variants scatter via a stateless 3-axis prime avalanche hash (consumes zero RNG state).
    /// </summary>
    [CreateAssetMenu(menuName = "Unity2D Gems/Phased Floor Variant Tile", fileName = "PhasedVariantTile")]
    public sealed class PhasedVariantTile : TileBase
    {
        public Sprite[] Variants;
        public int Seed = 1337;

        [Tooltip("Enable when Variants holds 16 sub-tiles laid out on a continuous 4x4 world pattern.")]
        public bool Use4x4WorldPhase;

        public static int PhaseAt(Vector3Int p)
        {
            return ((-p.y & 3) << 2) | (p.x & 3);
        }

        public Sprite ResolveSprite(Vector3Int pos)
        {
            if (Variants == null || Variants.Length == 0) return null;
            if (Use4x4WorldPhase && Variants.Length == 16)
                return Variants[PhaseAt(pos)];

            uint h;
            unchecked
            {
                h = (uint)Seed
                  ^ (uint)pos.x * 0x9e3779b9u
                  ^ (uint)pos.y * 0x85ebca6bu
                  ^ (uint)pos.z * 0xc2b2ae35u;
                h ^= h >> 16;
                h *= 0x7feb352du;
                h ^= h >> 15;
                h *= 0x846ca68bu;
                h ^= h >> 16;
            }
            return Variants[h % (uint)Variants.Length];
        }

        public override void GetTileData(Vector3Int position, ITilemap tilemap, ref TileData tileData)
        {
            tileData.sprite = ResolveSprite(position);
            tileData.color = Color.white;
            tileData.transform = Matrix4x4.identity;
            tileData.flags = TileFlags.LockAll;
            tileData.colliderType = Tile.ColliderType.None;
            tileData.gameObject = null;
        }
    }
}
