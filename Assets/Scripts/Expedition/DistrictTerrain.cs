using UnityEngine;
using UnityEngine.Tilemaps;

namespace Dandelion.Expedition
{
    [CreateAssetMenu(menuName = "Dandelion/District terrain")]
    public sealed class DistrictTerrain : ScriptableObject
    {
        [SerializeField] private TileBase floor;
        [SerializeField] private TileBase[] floorWear;
        [SerializeField] private TileBase[] corridors;
        [SerializeField] private TileBase[] walls;
        [SerializeField] private TileBase threshold;

        [SerializeField] private TileBase[] continuousFloor;
        [SerializeField] private TileBase[] edgeWear;
        [SerializeField] private TileBase openGate;
        [SerializeField] private TileBase closedGate;

        internal TileBase OpenGate => openGate;
        internal TileBase ClosedGate => closedGate;

        internal bool HasContinuousFloor => continuousFloor?.Length == 16;
        internal TileBase EdgeWear(int mask) => mask > 0 && mask <= edgeWear?.Length ? edgeWear[mask - 1] : null;

        // 四乘四格從整片週期貼圖取樣，讓通道與房間共用同一片地坪。
        internal TileBase ContinuousFloorAt(Vector2Int cell) => continuousFloor[(cell.y & 3) * 4 + (cell.x & 3)];

        private static readonly Vector2Int[] Edges = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
        public TileBase Threshold => threshold;

        internal TileBase FloorAt(Vector2Int cell)
        {
            uint hash = unchecked((uint)(cell.x * 73856093 ^ cell.y * 19349663));
            hash ^= hash >> 13;
            int variant = (int)(hash % 13) - 11;
            return variant >= 0 && variant < floorWear.Length ? floorWear[variant] : floor;
        }

        internal TileBase Corridor(int mask, out int clockwiseTurns)
        {
            for (int turns = 0; turns < 4; turns++)
            {
                int index = mask switch { 0 => 0, 1 => 1, 3 => 2, 5 => 3, 7 => 4, 15 => 5, _ => -1 };
                if (index >= 0)
                {
                    clockwiseTurns = turns;
                    return corridors[index];
                }
                mask = ((mask >> 1) | (mask << 3)) & 15;
            }
            clockwiseTurns = 0;
            return corridors[0];
        }

        internal TileBase Wall(int mask) => walls[mask];

        internal static int Connections(Vector2Int cell, System.Func<Vector2Int, bool> contains, bool checkCorners)
        {
            int mask = 0;
            for (int i = 0; i < Edges.Length; i++)
                if (contains(cell + Edges[i]))
                    mask |= 1 << i;
            if (checkCorners)
            {
                for (int i = 0; i < Edges.Length; i++)
                {
                    int next = (i + 1) % Edges.Length;
                    int adjacent = (1 << i) | (1 << next);
                    if ((mask & adjacent) == adjacent && contains(cell + Edges[i] + Edges[next]))
                        mask |= 1 << (i + 4);
                }
            }
            return mask;
        }
    }
}
