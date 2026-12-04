using UnityEngine;
using UnityEngine.Tilemaps;

namespace Dandelion.Expedition
{
    [DisallowMultipleComponent]
    public sealed class DistrictRoomTemplate : MonoBehaviour
    {
        [Tooltip("Tilemap holding this template's floor. Blank cells cannot be walked on.")]
        public Tilemap ground;
        [Tooltip("Optional blocking tiles or furniture.")]
        public Tilemap obstacles;
        [Tooltip("Tilemap coordinate matching local room cell (0, 0).")]
        public Vector2Int origin;
        [Tooltip("Local floor cells whose visual can be replaced by the generated floor style.")]
        public Vector2Int[] replaceableFloor = System.Array.Empty<Vector2Int>();

        public TileBase GroundAt(Vector2Int localCell) => ground.GetTile((Vector3Int)(localCell + origin));
        public TileBase ObstacleAt(Vector2Int localCell) =>
            obstacles != null ? obstacles.GetTile((Vector3Int)(localCell + origin)) : null;
    }
}
