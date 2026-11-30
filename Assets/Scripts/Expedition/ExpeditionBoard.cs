using System;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Dandelion.Expedition
{
    [RequireComponent(typeof(Grid))]
    public sealed class ExpeditionBoard : MonoBehaviour
    {
        private static readonly Vector2Int[] Cardinal = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

        [SerializeField] private Tilemap ground;
        [SerializeField] private Tilemap obstacles;
        [SerializeField] private Tilemap warning;
        [SerializeField] private Tilemap aim;
        [SerializeField] private Tilemap fog;
        [SerializeField] private TileBase warningTile;
        [SerializeField] private TileBase aimTile;
        [SerializeField] private TileBase fogTile;
        [SerializeField] private Transform entry;
        [SerializeField] private Transform exit;
        [SerializeField] private Transform vouchers;
        [SerializeField] private Transform shop;
        [SerializeField] private Transform researcher;
        [SerializeField] private Transform heavySwitch;
        [SerializeField] private Transform hazard;
        [SerializeField] private RectInt[] rooms;
        [SerializeField] private string[] roomSigns = Array.Empty<string>();
        [SerializeField] private RectInt refuge;
        [SerializeField] private Tilemap refugeDoors;
        [SerializeField] private Transform crate;
        [SerializeField] private Transform crateSwitch;
        [SerializeField] private Transform dropPlate;
        [SerializeField] private Transform trapSupply;
        [SerializeField] private Transform decoySupply;
        [SerializeField] private Transform powderSupply;
        [SerializeField] private Tilemap placedTraps;
        [SerializeField] private TileBase placedTrapTile;
        [SerializeField] private RectInt bossArea;
        [SerializeField] private ExpeditionEnemyPlacement[] enemyPlacements;
        private Vector2Int[] spawnCells;
        private Vector2Int? crateStart;

        public Vector2Int Entry => Cell(entry);
        public Vector2Int Exit => Cell(exit);
        public Vector2Int? Vouchers => OptionalCell(vouchers);
        public Vector2Int? Shop => OptionalCell(shop);
        public Vector2Int? Researcher => OptionalCell(researcher);
        public Vector2Int? HeavySwitch => OptionalCell(heavySwitch);
        public Vector2Int? Hazard => OptionalCell(hazard);
        public Vector2Int? CrateSwitch => OptionalCell(crateSwitch);
        public Vector2Int? DropPlate => OptionalCell(dropPlate);
        public Vector2Int? TrapSupply => OptionalCell(trapSupply);
        public Vector2Int? DecoySupply => OptionalCell(decoySupply);
        public Vector2Int? PowderSupply => OptionalCell(powderSupply);
        public bool HasMechanisms => crate != null && crateSwitch != null && dropPlate != null && trapSupply != null &&
            decoySupply != null && placedTraps != null && placedTrapTile != null;
        public ExpeditionEnemyPlacement[] Enemies => enemyPlacements;
        public bool HasBossArea => bossArea.width > 0 && bossArea.height > 0;
        public BoundsInt GroundBounds => ground.cellBounds;
        public int RoomCount => Math.Min(rooms.Length, roomSigns.Length);

        public bool Blocks(Vector2Int cell) => !ground.HasTile((Vector3Int)cell) || obstacles.HasTile((Vector3Int)cell);
        public bool InBossArea(Vector2Int cell) => bossArea.Contains(cell);
        public bool InRefuge(Vector2Int cell) => refuge.Contains(cell);
        public Vector2Int Cell(Transform marker) => Cell(marker.position);
        public Vector2Int Cell(Vector3 world) => (Vector2Int)GetComponent<Grid>().WorldToCell(world);
        public Vector3 Center(Vector2Int cell) => GetComponent<Grid>().GetCellCenterWorld((Vector3Int)cell);

        public int DiscoveryMask(Vector2Int cell)
        {
            for (int index = 0; index < rooms.Length; index++)
            {
                if (rooms[index].Contains(cell))
                    return 1 << index;
            }
            return 0;
        }

        public string RoomSign(Vector2Int cell, int discovered)
        {
            int currentRoom = DiscoveryMask(cell);
            foreach (Vector2Int offset in Cardinal)
            {
                Vector2Int adjacent = cell + offset;
                if (Blocks(adjacent))
                    continue;
                for (int index = 0; index < RoomCount; index++)
                {
                    int mask = 1 << index;
                    if ((discovered & mask) == 0 && mask != currentRoom && rooms[index].Contains(adjacent))
                        return $"Door sign: {roomSigns[index]}";
                }
            }
            return InRefuge(cell) ? "Safe work station" : null;
        }

        public string SignName(int roomIndex) => roomSigns[roomIndex];

        public int VisibleRooms(Vector2Int cell)
        {
            int seen = DiscoveryMask(cell);
            foreach (Vector2Int offset in Cardinal)
            {
                Vector2Int adjacent = cell + offset;
                if (!Blocks(adjacent))
                    seen |= DiscoveryMask(adjacent);
            }
            return seen;
        }

        public void Redraw(FloorProgress progress, System.Collections.Generic.IEnumerable<Vector2Int> targets,
            bool hasSpecialty = false, bool exploration = false)
        {
            if (refugeDoors != null)
                refugeDoors.gameObject.SetActive(exploration);
            RedrawMechanisms(progress);
            if (vouchers != null)
                vouchers.gameObject.SetActive(!progress.voucherTaken || (hasSpecialty && (!progress.specialtyTaken || !progress.clothTaken)));
            warning.ClearAllTiles();
            foreach (EnemyProgress enemy in progress.enemies)
            {
                Transform actor = enemyPlacements[enemy.placement].actor;
                if (enemy.health > 0)
                    actor.position = Center(enemy.position) + (enemy.kind == EnemyKind.TestRobot ? new Vector3(0.5f, 0.5f) : Vector3.zero);
                actor.gameObject.SetActive(enemy.health > 0 && (progress.discoveredRooms & DiscoveryMask(enemy.position)) != 0);
                foreach (Vector2Int cell in enemy.warning)
                    if (!exploration || IsDiscovered(progress, cell))
                        warning.SetTile((Vector3Int)cell, warningTile);
            }
            aim.ClearAllTiles();
            foreach (Vector2Int target in targets)
                aim.SetTile((Vector3Int)target, aimTile);

            fog.ClearAllTiles();
            foreach (Vector3Int cell in ground.cellBounds.allPositionsWithin)
            {
                int room = DiscoveryMask((Vector2Int)cell);
                if (room != 0 && (progress.discoveredRooms & room) == 0 && ground.HasTile(cell))
                    fog.SetTile(cell, fogTile);
            }
        }

        public bool IsDiscovered(FloorProgress progress, Vector2Int cell)
        {
            int room = DiscoveryMask(cell);
            return room == 0 || (progress.discoveredRooms & room) != 0;
        }

        private void RedrawMechanisms(FloorProgress progress)
        {
            if (!HasMechanisms)
                return;

            FloorMechanisms mechanisms = progress.mechanisms;
            bool active = mechanisms != null;
            crate.gameObject.SetActive(active && IsDiscovered(progress, mechanisms.crate));
            crateSwitch.gameObject.SetActive(active && IsDiscovered(progress, CrateSwitch.Value));
            dropPlate.gameObject.SetActive(active && IsDiscovered(progress, DropPlate.Value));
            trapSupply.gameObject.SetActive(active && !mechanisms.supplyTaken && IsDiscovered(progress, TrapSupply.Value));
            decoySupply.gameObject.SetActive(active && !mechanisms.decoyTaken && IsDiscovered(progress, DecoySupply.Value));
            if (powderSupply != null)
                powderSupply.gameObject.SetActive(active && !mechanisms.powderTaken && IsDiscovered(progress, PowderSupply.Value));
            placedTraps.ClearAllTiles();
            if (!active)
                return;

            crate.position = Center(mechanisms.crate);
            foreach (Vector2Int trap in mechanisms.traps)
                if (IsDiscovered(progress, trap))
                    placedTraps.SetTile((Vector3Int)trap, placedTrapTile);
        }

        public void RememberSpawnCells()
        {
            crateStart = OptionalCell(crate);
            spawnCells = new Vector2Int[enemyPlacements.Length];
            for (int index = 0; index < enemyPlacements.Length; index++)
                spawnCells[index] = Cell(enemyPlacements[index].actor);
        }

        public FloorProgress NewProgress(ExpeditionDifficulty difficulty, bool useMechanisms = false)
        {
            var progress = new FloorProgress
            {
                mechanisms = useMechanisms && crateStart.HasValue ? new FloorMechanisms { crate = crateStart.Value } : null
            };
            for (int index = 0; index < enemyPlacements.Length; index++)
            {
                ExpeditionEnemyPlacement placement = enemyPlacements[index];
                Vector2Int position = spawnCells[index];
                bool enabled = !placement.hardOnly || difficulty == ExpeditionDifficulty.Hard;
                progress.enemies.Add(new EnemyProgress
                {
                    kind = placement.kind,
                    placement = index,
                    position = position,
                    room = DiscoveryMask(position),
                    health = enabled ? Health(placement.kind) : 0
                });
            }
            return progress;
        }

        public static int Health(EnemyKind kind) => kind switch
        {
            EnemyKind.GiantShawarma => 12,
            EnemyKind.TestRobot => 10,
            EnemyKind.PalletTug => 6,
            _ => 4
        };

        private Vector2Int? OptionalCell(Transform marker) => marker == null ? null : Cell(marker);
    }

    [Serializable]
    public sealed class ExpeditionEnemyPlacement
    {
        public Transform actor;
        public EnemyKind kind;
        public bool hardOnly;
        public Vector2Int[] patrol = Array.Empty<Vector2Int>();
    }
}
