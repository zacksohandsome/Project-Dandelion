using System;
using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Dandelion.Expedition
{
    public static class DistrictLayout
    {
        private static readonly Vector2Int[] Cardinal =
            { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
        private const int PlacementAttempts = 32;

        public static bool UsesAlternate(int seed, CargoDistrict district, int floor)
        {
            // Keep map selection independent of combat rolls and the order in which floors are visited.
            uint value = unchecked((uint)seed + 0x9E3779B9u * ((uint)district * 2u + (uint)floor));
            value ^= value >> 16;
            value = unchecked(value * 0x85EBCA6Bu);
            value ^= value >> 13;
            return (value & 1u) != 0;
        }

        public static bool TryGenerate(DistrictDefinition district, int seed, out DistrictFloorLayout[] floors, out string error)
        {
            floors = null;
            if (district == null || district.floors == null ||
                district.floors.Length is < 1 or > DistrictDefinition.MaximumFloors ||
                district.ground == null || district.wall == null)
            {
                error = "A district needs ground and wall tiles and one to sixteen floors.";
                return false;
            }
            if (!ValidateTileOwnership(district, out error))
                return false;

            var result = new DistrictFloorLayout[district.floors.Length];
            int random = seed == 0 ? 1 : seed;
            for (int index = 0; index < result.Length; index++)
            {
                if (TryGenerateFloor(district.floors[index], ref random, out result[index], out error))
                    continue;
                error = $"{district.district}, floor {index + 1}: {error}";
                return false;
            }
            floors = result;
            error = null;
            return true;
        }

        private static bool ValidateTileOwnership(DistrictDefinition district, out string error)
        {
            error = null;
            if (district.requireThemedTiles && (district.corridor == null || district.door == null || district.prop == null))
            {
                error = $"{district.district}: the corridor, threshold or prop tile is missing.";
                return false;
            }
            var restricted = new Dictionary<TileBase, CargoDistrict>();
            foreach (DistrictDefinition owner in Resources.LoadAll<DistrictDefinition>("Districts"))
                if (owner.district != district.district)
                    foreach (TileBase tile in owner.districtOnlyTiles ?? Array.Empty<TileBase>())
                        if (tile != null)
                            restricted.TryAdd(tile, owner.district);

            string Check(string location, params TileBase[] tiles)
            {
                foreach (TileBase tile in tiles)
                    if (tile != null && restricted.TryGetValue(tile, out CargoDistrict owner))
                        return $"{district.district}, {location}: tile {tile.name} belongs to {owner}.";
                return null;
            }

            error = Check("district defaults", district.ground, district.wall, district.corridor, district.door, district.prop);
            for (int floorIndex = 0; error == null && floorIndex < district.floors.Length; floorIndex++)
            {
                DistrictFloorDefinition floor = district.floors[floorIndex];
                if (floor == null)
                    continue;
                string location = $"floor {floorIndex + 1}";
                error = Check(location, floor.ground, floor.wall, floor.corridor, floor.door, floor.prop);
                foreach (DistrictRoomDefinition room in floor.rooms ?? Array.Empty<DistrictRoomDefinition>())
                {
                    if (error != null || room == null)
                        break;
                    error = Check($"{location}, room {room.sign}", room.ground, room.wall, room.door, room.prop);
                    if (error != null || room.template == null || room.template.ground == null ||
                        room.size.x is < 2 or > 128 || room.size.y is < 2 or > 128)
                        continue;
                    foreach (Vector2Int cell in new RectInt(Vector2Int.zero, room.size).allPositionsWithin)
                    {
                        error = Check($"{location}, room {room.sign} at {cell}", room.template.GroundAt(cell), room.template.ObstacleAt(cell));
                        if (error != null)
                            break;
                    }
                }
            }
            return error == null;
        }

        private static bool TryGenerateFloor(DistrictFloorDefinition floor, ref int random,
            out DistrictFloorLayout layout, out string error)
        {
            layout = null;
            error = Validate(floor);
            if (error != null)
                return false;

            for (int attempt = 0; attempt < PlacementAttempts; attempt++)
                if (TryPlaceFloor(floor, ref random, out layout))
                    return true;
            error = $"Could not place reachable rooms, corridors and exit in {floor.maximumSize.x} × {floor.maximumSize.y} cells.";
            return false;
        }

        private static string Validate(DistrictFloorDefinition floor)
        {
            if (floor == null || floor.maximumSize.x is < 5 or > 128 || floor.maximumSize.y is < 5 or > 128 ||
                floor.rooms == null || floor.rooms.Length is < 1 or > DistrictFloorDefinition.MaximumRooms ||
                floor.extraConnections < 0)
                return "Invalid floor size, room count or extra corridor count.";

            if (floor.shop is { enabled: true } && !floor.shop.IsValid())
                return "Invalid supply counter attendant, product, quantity or price.";
            if (floor.enemyTotals != null && (Array.Exists(floor.enemyTotals, total => total == null ||
                total.count is < 0 or > 256 || !Enum.IsDefined(typeof(EnemyKind), total.kind)) ||
                floor.enemyTotals.Select(total => (total.kind, total.hardOnly)).Distinct().Count() != floor.enemyTotals.Length))
                return "Enemy totals must be valid, unique per kind and difficulty, and at most 256.";
            if (floor.lootTotals != null && (Array.Exists(floor.lootTotals, total => total == null ||
                total.stacks is < 0 or > 256 || total.quantityPerStack is < 1 or > CargoStack.MaximumStoredQuantity ||
                total.kind == CargoKind.Gear || !Enum.IsDefined(typeof(CargoKind), total.kind)) ||
                floor.lootTotals.Select(total => total.kind).Distinct().Count() != floor.lootTotals.Length))
                return "Cargo totals must use unique cargo kinds, valid quantities and at most 256 stacks per kind.";

            var uniqueMarkers = new HashSet<DistrictMarkerKind>();
            bool hasRefuge = false;
            for (int index = 0; index < floor.rooms.Length; index++)
            {
                DistrictRoomDefinition room = floor.rooms[index];
                if (room == null || room.size.x < 2 || room.size.y < 2 ||
                    room.size.x > floor.maximumSize.x - 2 || room.size.y > floor.maximumSize.y - 2)
                    return $"Room {index + 1} does not fit within the outer wall.";
                if (room.connectFrom < 0 || room.connectFrom > index)
                    return $"Room {index + 1} must connect to an earlier room.";
                if (room.bossRoom && (index != floor.rooms.Length - 1 || index == 0 || !floor.exitInBossRoom))
                    return $"Room {index + 1}: a one-way boss room must be last and contain the exit.";
                string problem = ValidateRoom(room);
                if (problem != null)
                    return $"Room {index + 1} ({room.sign}): {problem}";
                foreach (DistrictMarker marker in room.markers ?? Array.Empty<DistrictMarker>())
                    if (!uniqueMarkers.Add(marker.kind))
                        return $"Room {index + 1} ({room.sign}): {marker.kind} was already set on this floor.";
                if (room.refuge.width > 0)
                {
                    if (hasRefuge)
                        return $"Room {index + 1} ({room.sign}): this floor already has a safe area.";
                    hasRefuge = true;
                }
            }
            if (uniqueMarkers.Contains(DistrictMarkerKind.Lever) != uniqueMarkers.Contains(DistrictMarkerKind.Press) ||
                uniqueMarkers.Contains(DistrictMarkerKind.Crate) != uniqueMarkers.Contains(DistrictMarkerKind.PressureSwitch) ||
                uniqueMarkers.Contains(DistrictMarkerKind.Crate) != uniqueMarkers.Contains(DistrictMarkerKind.DropPlate))
                return "Place every marker in each configured mechanism.";
            if (floor.shop is { enabled: true } && !uniqueMarkers.Contains(DistrictMarkerKind.Shop))
                return "Supply counter settings require a shop marker inside a safe area.";
            return floor.exitInBossRoom && !floor.rooms[^1].bossRoom ? "Exit requires a boss room." : null;
        }

        private static string ValidateRoom(DistrictRoomDefinition room)
        {
            var bounds = new RectInt(Vector2Int.zero, room.size);
            var occupied = new HashSet<Vector2Int>();
            foreach (Vector2Int cell in room.obstacles ?? Array.Empty<Vector2Int>())
                if (!bounds.Contains(cell) || !occupied.Add(cell))
                    return "Blocked cells must be distinct and inside the room.";
            if (room.template != null && room.template.ground == null)
                return "The room prefab is missing its floor Tilemap.";
            AddTemplateObstacles(room, bounds, occupied);
            foreach (Vector2Int entrance in room.entrances ?? Array.Empty<Vector2Int>())
                if (!bounds.Contains(entrance) || !Perimeter(bounds, entrance) || occupied.Contains(entrance))
                    return "Each entrance must be an open perimeter cell.";
            if (room.refuge.width < 0 || room.refuge.height < 0 || (room.refuge.width == 0) != (room.refuge.height == 0) ||
                (room.refuge.width > 0 && (!bounds.Contains(room.refuge.min) || !bounds.Contains(room.refuge.max - Vector2Int.one))))
                return "The safe area must be contained in the room.";
            foreach (Vector2Int cell in room.refuge.allPositionsWithin)
                if (occupied.Contains(cell))
                    return "The safe area must have unobstructed floor.";
            foreach (DistrictMarker marker in room.markers ?? Array.Empty<DistrictMarker>())
                if (marker == null || !Enum.IsDefined(typeof(DistrictMarkerKind), marker.kind) ||
                    !bounds.Contains(marker.cell) || !occupied.Add(marker.cell) ||
                    (marker.kind == DistrictMarkerKind.Shop && !room.refuge.Contains(marker.cell)))
                    return "Interaction markers must use distinct open cells, with the shop in the safe area.";
            foreach (DistrictEnemySpawn enemy in room.enemies ?? Array.Empty<DistrictEnemySpawn>())
            {
                if (enemy == null || !Enum.IsDefined(typeof(EnemyKind), enemy.kind))
                    return "Invalid enemy placement.";
                if (enemy.kind == EnemyKind.TestRobot && (room.size.x < 4 || room.size.y < 4))
                    return "A two-by-two enemy requires a room at least 4 × 4.";
                foreach (Vector2Int cell in Footprint(enemy.kind, enemy.cell))
                    if (!bounds.Contains(cell) || room.refuge.Contains(cell) || !occupied.Add(cell))
                        return "Enemy footprints must fit without overlapping obstacles or another spawn.";
            }
            foreach (DistrictLootSpawn item in room.loot ?? Array.Empty<DistrictLootSpawn>())
                if (item == null || !item.IsValid() || !bounds.Contains(item.cell) || !occupied.Add(item.cell))
                    return "Fixed cargo stacks must use distinct open cells and valid quantities.";
            return null;
        }

        private static bool TryPlaceFloor(DistrictFloorDefinition floor, ref int random, out DistrictFloorLayout layout)
        {
            layout = null;
            var interior = new RectInt(Vector2Int.one, floor.maximumSize - new Vector2Int(2, 2));
            if (!TryPlaceRooms(floor.rooms, interior, ref random, out RectInt[] rooms))
                return false;

            var open = new HashSet<Vector2Int>();
            var enemies = new List<DistrictEnemySpawn>();
            var loot = new List<DistrictLootSpawn>();
            var markers = new List<DistrictMarker>();
            var ice = new List<Vector2Int>();
            var conveyor = new List<Vector2Int>();
            var doors = new HashSet<Vector2Int>();
            RectInt refuge = default;
            for (int index = 0; index < rooms.Length; index++)
            {
                RectInt room = rooms[index];
                DistrictRoomDefinition definition = floor.rooms[index];
                var blocked = new HashSet<Vector2Int>(definition.obstacles ?? Array.Empty<Vector2Int>());
                var local = new RectInt(Vector2Int.zero, room.size);
                AddTemplateObstacles(definition, local, blocked);
                foreach (Vector2Int cell in local.allPositionsWithin)
                    if (!blocked.Contains(cell))
                        open.Add(room.min + cell);
                foreach (DistrictEnemySpawn enemy in definition.enemies ?? Array.Empty<DistrictEnemySpawn>())
                    enemies.Add(new DistrictEnemySpawn { kind = enemy.kind, cell = room.min + enemy.cell, hardOnly = enemy.hardOnly });
                foreach (DistrictLootSpawn item in definition.loot ?? Array.Empty<DistrictLootSpawn>())
                    loot.Add(new DistrictLootSpawn { kind = item.kind, cell = room.min + item.cell, quantity = item.quantity });
                foreach (DistrictMarker marker in definition.markers ?? Array.Empty<DistrictMarker>())
                    markers.Add(new DistrictMarker { kind = marker.kind, cell = room.min + marker.cell });
                foreach (Vector2Int cell in definition.ice ?? Array.Empty<Vector2Int>())
                    ice.Add(room.min + cell);
                foreach (Vector2Int cell in definition.conveyor ?? Array.Empty<Vector2Int>())
                    conveyor.Add(room.min + cell);
                if (definition.refuge.width > 0)
                {
                    if (refuge.width > 0)
                        return false;
                    refuge = new RectInt(room.min + definition.refuge.min, definition.refuge.size);
                }
            }

            int boss = floor.exitInBossRoom ? rooms.Length - 1 : -1;
            for (int index = 1; index < rooms.Length; index++)
                if (!Connect(floor.rooms, rooms, interior,
                    floor.rooms[index].connectFrom > 0 ? floor.rooms[index].connectFrom - 1 : index - 1, index, open, doors))
                    return false;
            int remaining = floor.extraConnections;
            for (int from = 0; from < rooms.Length && remaining > 0; from++)
                for (int to = from + 2; to < rooms.Length && remaining > 0; to++)
                    if (to != boss && Connect(floor.rooms, rooms, interior, from, to, open, doors, extra: true))
                        remaining--;

            var occupied = new HashSet<Vector2Int>(enemies.SelectMany(enemy => Footprint(enemy.kind, enemy.cell)));
            occupied.UnionWith(loot.Select(item => item.cell));
            occupied.UnionWith(markers.Select(marker => marker.cell));
            foreach (Vector2Int safeCell in refuge.allPositionsWithin)
                occupied.Add(safeCell);
            if (!Choose(open, rooms[0].Contains, occupied, ref random, out Vector2Int entry))
                return false;
            occupied.Add(entry);
            bool ExitRoom(Vector2Int cell) => boss >= 0 ? rooms[boss].Contains(cell) : Array.Exists(rooms, room => room.Contains(cell));
            if (!Choose(open, ExitRoom, occupied, ref random, out Vector2Int exit))
                return false;
            occupied.Add(exit);
            if (!Distribute(floor, rooms, boss, open, occupied, enemies, loot, ref random))
                return false;

            var bossCells = new HashSet<Vector2Int>(enemies.Where(enemy => boss >= 0 && rooms[boss].Contains(enemy.cell))
                .SelectMany(enemy => Footprint(enemy.kind, enemy.cell)));
            HashSet<Vector2Int> reachable = Reachable(entry, cell => !open.Contains(cell));
            if (reachable.Count != open.Count || (bossCells.Count > 0 && !Reachable(entry,
                cell => !open.Contains(cell) || bossCells.Contains(cell)).Contains(exit)))
                return false;

            DistrictMarker crate = markers.Find(marker => marker.kind == DistrictMarkerKind.Crate);
            if (crate != null)
            {
                bool Blocks(Vector2Int cell) => cell == crate.cell || !open.Contains(cell);
                HashSet<Vector2Int> withoutCrate = Reachable(entry, Blocks);
                if (!withoutCrate.Contains(exit) || Array.Exists(rooms, room => !withoutCrate.Any(room.Contains)) || !Cardinal.Any(direction =>
                    withoutCrate.Contains(crate.cell - direction) && !Blocks(crate.cell + direction)) ||
                    markers.Any(marker => marker != crate && !withoutCrate.Contains(marker.cell)))
                    return false;
            }

            var walls = new HashSet<Vector2Int>();
            foreach (Vector2Int cell in open)
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                    {
                        Vector2Int neighbor = cell + new Vector2Int(x, y);
                        if (!open.Contains(neighbor))
                            walls.Add(neighbor);
                    }
            layout = new DistrictFloorLayout
            {
                size = floor.maximumSize,
                rooms = rooms,
                signs = Array.ConvertAll(floor.rooms, room => room.sign ?? ""),
                entry = entry,
                exit = exit,
                bossRoom = boss,
                enemies = enemies.ToArray(),
                walkable = Ordered(open),
                walls = Ordered(walls),
                refuge = refuge,
                markers = markers.ToArray(),
                loot = loot.ToArray(),
                ice = ice.ToArray(),
                conveyor = conveyor.ToArray(),
                doorCells = Ordered(doors),
                shop = floor.shop is not { enabled: true } ? null : new DistrictShop
                {
                    enabled = true,
                    attendant = floor.shop.attendant,
                    item = floor.shop.item,
                    quantity = floor.shop.quantity,
                    voucherPrice = floor.shop.voucherPrice,
                    recovery = floor.shop.recovery,
                    additionalStock = floor.shop.additionalStock?.ToArray() ?? Array.Empty<RegionalSupply>()
                }
            };
            return layout.IsValid();
        }

        private static bool Distribute(DistrictFloorDefinition floor, RectInt[] rooms, int boss,
            HashSet<Vector2Int> open, HashSet<Vector2Int> occupied, List<DistrictEnemySpawn> enemies,
            List<DistrictLootSpawn> loot, ref int random)
        {
            RectInt[] ordinary = boss >= 0 ? rooms[..boss] : rooms;
            bool OrdinaryCell(Vector2Int cell) => Array.Exists(ordinary, room => room.Contains(cell));
            foreach (DistrictEnemyTotal total in floor.enemyTotals ?? Array.Empty<DistrictEnemyTotal>())
            {
                int fixedCount = enemies.Count(enemy => enemy.kind == total.kind && enemy.hardOnly == total.hardOnly &&
                    OrdinaryCell(enemy.cell));
                if (fixedCount > total.count)
                    return false;
                for (int index = fixedCount; index < total.count; index++)
                {
                    bool Fits(Vector2Int cell) => Array.Exists(ordinary, room =>
                        room.Contains(cell) && (total.kind != EnemyKind.TestRobot || (room.width >= 4 && room.height >= 4)) &&
                        Footprint(total.kind, cell).All(part => room.Contains(part) && open.Contains(part) && !occupied.Contains(part)));
                    if (!Choose(open, Fits, occupied, ref random, out Vector2Int cell))
                        return false;
                    occupied.UnionWith(Footprint(total.kind, cell));
                    enemies.Add(new DistrictEnemySpawn { kind = total.kind, cell = cell, hardOnly = total.hardOnly });
                }
            }
            foreach (DistrictLootTotal total in floor.lootTotals ?? Array.Empty<DistrictLootTotal>())
            {
                int fixedCount = loot.Count(item => item.kind == total.kind && OrdinaryCell(item.cell));
                if (fixedCount > total.stacks)
                    return false;
                for (int index = fixedCount; index < total.stacks; index++)
                {
                    if (!Choose(open, OrdinaryCell, occupied, ref random, out Vector2Int cell))
                        return false;
                    occupied.Add(cell);
                    loot.Add(new DistrictLootSpawn { kind = total.kind, cell = cell, quantity = total.quantityPerStack });
                }
            }
            return true;
        }

        private static bool TryPlaceRooms(DistrictRoomDefinition[] definitions, RectInt interior, ref int random, out RectInt[] rooms)
        {
            rooms = new RectInt[definitions.Length];
            for (int index = 0; index < rooms.Length; index++)
            {
                Vector2Int size = definitions[index].size;
                bool placed = false;
                for (int attempt = 0; attempt < PlacementAttempts; attempt++)
                {
                    var origin = interior.min + new Vector2Int(
                        DeterministicRoll.Next(ref random, interior.width - size.x + 1),
                        DeterministicRoll.Next(ref random, interior.height - size.y + 1));
                    var candidate = new RectInt(origin, size);
                    var clearance = new RectInt(origin - Vector2Int.one, size + new Vector2Int(2, 2));
                    if (Array.FindIndex(rooms, 0, index, room => room.Overlaps(clearance)) >= 0)
                        continue;
                    rooms[index] = candidate;
                    placed = true;
                    break;
                }
                if (!placed)
                    return false;
            }
            return true;
        }

        private static bool Connect(DistrictRoomDefinition[] definitions, RectInt[] rooms, RectInt interior,
            int from, int to, HashSet<Vector2Int> open, HashSet<Vector2Int> doors, bool extra = false)
        {
            HashSet<Vector2Int> starts = Entrances(definitions[from], rooms[from], open);
            HashSet<Vector2Int> ends = Entrances(definitions[to], rooms[to], open);
            var queue = new Queue<Vector2Int>(Ordered(starts));
            var previous = new Dictionary<Vector2Int, Vector2Int>();
            foreach (Vector2Int start in starts)
                previous.Add(start, start);
            while (queue.TryDequeue(out Vector2Int cell))
            {
                if (ends.Contains(cell))
                {
                    bool changed = false;
                    Vector2Int destination = cell;
                    while (previous[cell] != cell)
                    {
                        changed |= open.Add(cell);
                        cell = previous[cell];
                    }
                    if (changed)
                    {
                        doors.Add(cell);
                        doors.Add(destination);
                    }
                    return changed;
                }
                bool approach = Cardinal.Any(offset => ends.Contains(cell + offset));
                foreach (Vector2Int direction in Cardinal)
                {
                    Vector2Int next = cell + direction;
                    if (!interior.Contains(next) ||
                        (!ends.Contains(next) && (approach || (extra && open.Contains(next)) ||
                            !CorridorHasClearance(next, cell, rooms, from, to, starts, ends))) ||
                        !previous.TryAdd(next, cell))
                        continue;
                    queue.Enqueue(next);
                }
            }
            return false;
        }

        // 平行走道與房間間保留一格牆。只允許走道在兩個指定接點直接接觸房間。
        private static bool CorridorHasClearance(Vector2Int next, Vector2Int previous, RectInt[] rooms,
            int from, int to, HashSet<Vector2Int> starts, HashSet<Vector2Int> ends)
        {
            for (int index = 0; index < rooms.Length; index++)
            {
                RectInt room = rooms[index];
                if (room.Contains(next))
                    return false;
                foreach (Vector2Int offset in Cardinal)
                {
                    Vector2Int neighbor = next + offset;
                    if (room.Contains(neighbor) && !(index == from && neighbor == previous && starts.Contains(previous)) &&
                        !(index == to && ends.Contains(neighbor)))
                        return false;
                }
            }
            return true;
        }

        private static HashSet<Vector2Int> Entrances(DistrictRoomDefinition definition, RectInt room, HashSet<Vector2Int> open)
        {
            IEnumerable<Vector2Int> cells = definition.entrances is { Length: > 0 }
                ? definition.entrances.Select(cell => room.min + cell)
                : open.Where(cell => room.Contains(cell) && Perimeter(room, cell));
            return new HashSet<Vector2Int>(cells.Where(open.Contains));
        }

        private static bool Perimeter(RectInt room, Vector2Int cell) =>
            cell.x == room.xMin || cell.x == room.xMax - 1 || cell.y == room.yMin || cell.y == room.yMax - 1;

        private static void AddTemplateObstacles(DistrictRoomDefinition definition, RectInt local, HashSet<Vector2Int> blocked)
        {
            DistrictRoomTemplate template = definition.template;
            if (template == null)
                return;
            foreach (Vector2Int cell in local.allPositionsWithin)
                if (template.GroundAt(cell) == null || template.ObstacleAt(cell) != null)
                    blocked.Add(cell);
        }

        private static IEnumerable<Vector2Int> Footprint(EnemyKind kind, Vector2Int origin)
        {
            int extent = kind == EnemyKind.TestRobot ? 2 : 1;
            for (int x = 0; x < extent; x++)
                for (int y = 0; y < extent; y++)
                    yield return origin + new Vector2Int(x, y);
        }

        private static Vector2Int[] Ordered(IEnumerable<Vector2Int> cells) =>
            cells.OrderBy(cell => cell.y).ThenBy(cell => cell.x).ToArray();

        private static bool Choose(HashSet<Vector2Int> open, Predicate<Vector2Int> inRoom,
            HashSet<Vector2Int> occupied, ref int random, out Vector2Int cell)
        {
            Vector2Int[] available = Ordered(open.Where(candidate => inRoom(candidate) && !occupied.Contains(candidate)));
            cell = available.Length == 0 ? default : available[DeterministicRoll.Next(ref random, available.Length)];
            return available.Length > 0;
        }

        private static HashSet<Vector2Int> Reachable(Vector2Int entry, Func<Vector2Int, bool> blocked)
        {
            var visited = new HashSet<Vector2Int> { entry };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(entry);
            while (queue.TryDequeue(out Vector2Int cell))
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                    {
                        Vector2Int next = cell + new Vector2Int(x, y);
                        if (GridGeometry.CanStep(cell, next, blocked) && visited.Add(next))
                            queue.Enqueue(next);
                    }
            return visited;
        }
    }
}
