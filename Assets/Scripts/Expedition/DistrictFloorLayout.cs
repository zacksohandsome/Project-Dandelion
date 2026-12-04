using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    [Serializable]
    public sealed class DistrictFloorLayout
    {
        public Vector2Int size;
        public RectInt[] rooms;
        public string[] signs;
        public Vector2Int[] walkable;
        public Vector2Int[] walls;
        public Vector2Int entry;
        public Vector2Int exit;
        public int bossRoom = -1;
        public DistrictEnemySpawn[] enemies;
        public RectInt refuge;
        public DistrictMarker[] markers;
        public DistrictShop shop;
        public DistrictLootSpawn[] loot;
        public Vector2Int[] ice;
        public Vector2Int[] conveyor;
        public Vector2Int[] doorCells;

        public Vector2Int? Marker(DistrictMarkerKind kind)
        {
            foreach (DistrictMarker marker in markers)
                if (marker.kind == kind)
                    return marker.cell;
            return null;
        }

        public bool IsValid()
        {
            if (size.x is < 5 or > 128 || size.y is < 5 or > 128 ||
                rooms == null || rooms.Length is < 1 or > DistrictFloorDefinition.MaximumRooms ||
                signs == null || signs.Length != rooms.Length || walkable == null || walls == null || enemies == null ||
                markers == null || bossRoom < -1 || bossRoom >= rooms.Length || entry == exit)
                return false;

            var bounds = new RectInt(Vector2Int.zero, size);
            var interior = new RectInt(Vector2Int.one, size - new Vector2Int(2, 2));
            var open = new HashSet<Vector2Int>(walkable);
            var blocked = new HashSet<Vector2Int>(walls);
            foreach (RectInt room in rooms)
                if (room.width < 2 || room.height < 2 || !interior.Contains(room.min) ||
                    !interior.Contains(room.max - Vector2Int.one))
                    return false;
            if (!rooms[0].Contains(entry) || !open.Contains(entry) || !open.Contains(exit) ||
                blocked.Overlaps(open) || !open.SetEquals(Array.FindAll(walkable, interior.Contains)) ||
                !blocked.SetEquals(Array.FindAll(walls, bounds.Contains)))
                return false;
            if ((ice != null && Array.Exists(ice, cell => !open.Contains(cell) || refuge.Contains(cell))) ||
                (conveyor != null && Array.Exists(conveyor, cell => !open.Contains(cell) || refuge.Contains(cell))))
                return false;
            if (doorCells != null && Array.Exists(doorCells, cell => !open.Contains(cell) ||
                !Array.Exists(rooms, room => room.Contains(cell))))
                return false;

            var occupied = new HashSet<Vector2Int> { entry, exit };
            var kinds = new HashSet<DistrictMarkerKind>();
            foreach (DistrictMarker marker in markers)
            {
                if (marker == null || !Enum.IsDefined(typeof(DistrictMarkerKind), marker.kind) || !kinds.Add(marker.kind) ||
                    !open.Contains(marker.cell) || !occupied.Add(marker.cell))
                    return false;
            }
            if (kinds.Contains(DistrictMarkerKind.Lever) != kinds.Contains(DistrictMarkerKind.Press) ||
                kinds.Contains(DistrictMarkerKind.Crate) != kinds.Contains(DistrictMarkerKind.PressureSwitch) ||
                kinds.Contains(DistrictMarkerKind.Crate) != kinds.Contains(DistrictMarkerKind.DropPlate))
                return false;
            if (Marker(DistrictMarkerKind.Shop) is Vector2Int shop && !refuge.Contains(shop))
                return false;
            if (this.shop is { enabled: true } && (!kinds.Contains(DistrictMarkerKind.Shop) || !this.shop.IsValid()))
                return false;
            foreach (DistrictEnemySpawn enemy in enemies)
            {
                if (enemy == null || !Enum.IsDefined(typeof(EnemyKind), enemy.kind))
                    return false;
                int extent = enemy.kind == EnemyKind.TestRobot ? 2 : 1;
                RectInt room = Array.Find(rooms, candidate => candidate.Contains(enemy.cell));
                for (int x = 0; x < extent; x++)
                    for (int y = 0; y < extent; y++)
                    {
                        Vector2Int cell = enemy.cell + new Vector2Int(x, y);
                        if (!room.Contains(cell) || !open.Contains(cell) || refuge.Contains(cell) || !occupied.Add(cell))
                            return false;
                    }
            }
            foreach (DistrictLootSpawn item in loot ?? Array.Empty<DistrictLootSpawn>())
                if (item == null || !item.IsValid() || !open.Contains(item.cell) || !occupied.Add(item.cell))
                    return false;
            return true;
        }
    }
}
