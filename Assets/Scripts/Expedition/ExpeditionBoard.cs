using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Dandelion.Expedition
{
    [ExecuteAlways]
    [RequireComponent(typeof(Grid))]
    public sealed class ExpeditionBoard : MonoBehaviour
    {
        private static readonly Vector2Int[] Cardinal = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
        private static readonly ProfilerMarker FogUpdateMarker = new("Dandelion.Fog.Update");

        [SerializeField] private Tilemap ground;
        [SerializeField] private Tilemap obstacles;
        [SerializeField] private Tilemap warning;
        [SerializeField] private Tilemap aim;
        [SerializeField] private Tilemap fog;
        [SerializeField] private TileBase warningTile;
        [SerializeField] private TileBase aimTile;
        [SerializeField] private TileBase routeTile;
        [SerializeField] private TileBase pressAreaTile;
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
        [SerializeField] private SpriteRenderer refugeFloor;
        [SerializeField] private SpriteRenderer refugeShield;
        [SerializeField] private Vector2Int refugeShieldCell;
        private bool showRefuge;
        [SerializeField] private Transform crate;
        [SerializeField] private Transform crateSwitch;
        [SerializeField] private Transform dropPlate;
        [SerializeField] private Transform trapSupply;
        [SerializeField] private Transform decoySupply;
        [SerializeField] private Transform recoverySupply;
        [SerializeField] private Transform powderSupply;
        [SerializeField] private Tilemap placedTraps;
        [SerializeField] private TileBase placedTrapTile;
        [SerializeField] private RectInt bossArea;
        [SerializeField] private ExpeditionEnemyPlacement[] enemyPlacements;
        private Vector2Int[] spawnCells;
        private Vector2Int? crateStart;
        private readonly HashSet<Vector3Int> coveredCells = new();
        private readonly List<Vector3Int> changedFogCells = new();
        private readonly List<TileBase> changedFogTiles = new();
        private readonly Dictionary<int, IReadOnlyList<Vector2Int>> renderedWarnings = new();
        private (int Rooms, bool Refuge)? renderedDiscovery;
        private bool hideUndiscoveredWarnings;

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
        public Vector2Int? RecoverySupply => OptionalCell(recoverySupply);
        public Vector2Int? PowderSupply => OptionalCell(powderSupply);
        public bool HasMechanisms => crate != null && crateSwitch != null && dropPlate != null && trapSupply != null &&
            decoySupply != null;
        public bool SupportsTraps => placedTraps != null && placedTrapTile != null;
        public ExpeditionEnemyPlacement[] Enemies => enemyPlacements;
        public bool HasBossArea => bossArea.width > 0 && bossArea.height > 0;
        public BoundsInt GroundBounds => ground.cellBounds;
        public int RoomCount => Math.Min(rooms.Length, roomSigns.Length);

        public bool HasGround(Vector2Int cell) => ground.HasTile((Vector3Int)cell);
        public bool Blocks(Vector2Int cell) => !HasGround(cell) || obstacles.HasTile((Vector3Int)cell);
        public bool InBossArea(Vector2Int cell) => bossArea.Contains(cell);
        public bool InRefuge(Vector2Int cell) => refuge.Contains(cell);
        public Vector2Int Cell(Transform marker) => Cell(marker.position);
        public Vector2Int Cell(Vector3 world) => (Vector2Int)GetComponent<Grid>().WorldToCell(world);
        public Vector3 Center(Vector2Int cell) => GetComponent<Grid>().GetCellCenterWorld((Vector3Int)cell);
        internal Transform CrateActor => crate;

        internal Vector3 EnemyCenter(int index, Vector2Int cell) => Center(cell) +
            (enemyPlacements[index].kind == EnemyKind.TestRobot ? new Vector3(.5f, .5f) : Vector3.zero);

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
            if (InRefuge(cell))
                return GameText.Get("map.safeAreaName", "Safe area / Supply station");
            int currentRoom = DiscoveryMask(cell);
            foreach (Vector2Int offset in Cardinal)
            {
                Vector2Int adjacent = cell + offset;
                if (Blocks(adjacent))
                    continue;
                if (InRefuge(adjacent))
                    return GameText.Get("map.safeAreaName", "Safe area / Supply station");
                for (int index = 0; index < RoomCount; index++)
                {
                    int mask = 1 << index;
                    if ((discovered & mask) == 0 && mask != currentRoom && rooms[index].Contains(adjacent))
                        return GameText.Get("map.doorSign", "Door sign: {0}", SignName(index));
                }
            }
            return null;
        }

        public string SignName(int roomIndex) => GameText.Ui(roomSigns[roomIndex]);
        public string SignDescription(int roomIndex)
        {
            string sign = roomSigns[roomIndex];
            return sign switch
            {
                "Service passage" => GameText.Get("map.signService", "Maintenance access. Follow this passage to the warehouse service areas."),
                "Supply station · safe door" => GameText.Get("map.safeStationSign", "Pursuit stops at the painted boundary. Cross the line from any open side."),
                "Arrival bay" => GameText.Get("map.signArrival", "Arrival bay. The receiving route begins here."),
                "Upper passage" => GameText.Get("map.signUpper", "Upper passage. Follow the aisle toward the next hall."),
                _ => GameText.Get("map.signArea", "The next doorway leads to {0}.", SignName(roomIndex))
            };
        }

        public int SignAt(Vector2Int cell, Vector2Int reader, bool exact)
        {
            Transform signs = transform.Find("Door signs");
            if (signs == null)
                return -1;
            int nearby = -1;
            for (int index = 0; index < RoomCount; index++)
            {
                Transform sign = signs.Find(roomSigns[index] + " sign");
                if (sign == null)
                    continue;
                Vector2Int position = Cell(sign);
                if (position == cell && Dandelion.Prototype.GridGeometry.ClearLine(reader, position, Blocks) &&
                    Dandelion.Prototype.GridGeometry.Distance(reader, position) <= 1)
                    return index;
                if (!exact && nearby < 0 && Dandelion.Prototype.GridGeometry.Distance(reader, position) == 1 &&
                    Dandelion.Prototype.GridGeometry.CanStep(reader, position, Blocks))
                    nearby = index;
            }
            return nearby;
        }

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

        private void LateUpdate()
        {
            if (!Application.IsPlaying(gameObject))
                UpdateRefugeLandmark();
        }

        private void UpdateRefugeLandmark()
        {
            bool visible = refuge.width > 0 && refuge.height > 0 && (!Application.IsPlaying(gameObject) || showRefuge);
            if (refugeFloor != null)
            {
                refugeFloor.enabled = visible;
                if (visible)
                {
                    Grid grid = GetComponent<Grid>();
                    Vector3 min = grid.CellToWorld((Vector3Int)refuge.min);
                    Vector3 max = grid.CellToWorld((Vector3Int)refuge.max);
                    refugeFloor.transform.position = (min + max) * .5f;
                    Vector3 size = refugeFloor.transform.InverseTransformVector(max - min);
                    refugeFloor.size = new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y));
                }
            }
            if (refugeShield != null)
            {
                bool roomForShield = refuge.width >= 2 && refuge.height >= 2 && InRefuge(refugeShieldCell);
                refugeShield.enabled = visible && roomForShield && !Blocks(refugeShieldCell) &&
                    Shop != refugeShieldCell && Researcher != refugeShieldCell;
                if (refugeShield.enabled)
                    refugeShield.transform.position = Center(refugeShieldCell);
            }
        }

        public void Redraw(FloorProgress progress, IEnumerable<Vector2Int> targets,
            bool hasSpecialty = false, bool exploration = false, bool showLootBags = false,
            IEnumerable<Vector2Int> route = null, IEnumerable<Vector2Int> pressArea = null,
            IEnumerable<Vector2Int> inspectionArea = null, bool showSafeArea = false)
        {
            showRefuge = showSafeArea;
            UpdateRefugeLandmark();
            RedrawMechanisms(progress, showLootBags);
            if (SupportsTraps)
            {
                placedTraps.ClearAllTiles();
                foreach (Vector2Int cell in progress.Traps)
                    if (IsDiscovered(progress, cell))
                        placedTraps.SetTile((Vector3Int)cell, placedTrapTile);
            }
            if (vouchers != null)
                vouchers.gameObject.SetActive(!showLootBags && (!progress.voucherTaken || (hasSpecialty && (!progress.specialtyTaken || !progress.clothTaken))));
            hideUndiscoveredWarnings = exploration;
            renderedWarnings.Clear();
            foreach (EnemyProgress enemy in progress.enemies)
            {
                Transform actor = enemyPlacements[enemy.placement].actor;
                if (enemy.health > 0)
                    actor.position = EnemyCenter(enemy.placement, enemy.position);
                SetEnemyVisibility(enemy, progress.discoveredRooms);
                if (enemy.warning.Count > 0)
                    renderedWarnings.Add(enemy.placement, enemy.warning.ToArray());
            }
            DrawOverlays(targets, route, pressArea, inspectionArea);
            UpdateFog(progress);
            DrawWarnings();
        }

        internal FloorProgress CaptureDiscovery(FloorProgress progress)
        {
            var arrival = new FloorProgress
            {
                discoveredRooms = progress.discoveredRooms,
                refugeVisited = progress.refugeVisited,
                mechanisms = progress.mechanisms == null ? null : new FloorMechanisms
                {
                    crate = progress.mechanisms.crate,
                    supplyTaken = progress.mechanisms.supplyTaken,
                    decoyTaken = progress.mechanisms.decoyTaken,
                    recoveryTaken = progress.mechanisms.recoveryTaken,
                    powderTaken = progress.mechanisms.powderTaken
                }
            };
            foreach (EnemyProgress enemy in progress.enemies)
                arrival.enemies.Add(new EnemyProgress { placement = enemy.placement, position = enemy.position, health = enemy.health });
            return arrival;
        }

        internal void PresentDiscovery(FloorProgress arrival, bool showLootBags, bool showSafeArea)
        {
            showRefuge = showSafeArea;
            UpdateRefugeLandmark();
            UpdateFog(arrival);
            RedrawMechanisms(arrival, showLootBags);
            foreach (EnemyProgress enemy in arrival.enemies)
                SetEnemyVisibility(enemy, arrival.discoveredRooms);
            DrawWarnings();
        }

        private void SetEnemyVisibility(EnemyProgress enemy, int rooms) => enemyPlacements[enemy.placement].actor.gameObject
            .SetActive(enemy.health > 0 && (rooms & DiscoveryMask(enemy.position)) != 0);

        internal bool IsPresented(Vector2Int cell) => renderedDiscovery is { } discovery && IsDiscovered(discovery.Rooms, discovery.Refuge, cell);

        private bool ShowsEnemyAt(Vector2Int cell) => renderedDiscovery is { } discovery && (discovery.Rooms & DiscoveryMask(cell)) != 0;

        internal void ShowEnemyApproach(int index, Vector2Int cell)
        {
            if (ShowsEnemyAt(cell))
                enemyPlacements[index].actor.gameObject.SetActive(true);
        }

        internal void PresentEnemyArrival(int index, Vector2Int cell) =>
            enemyPlacements[index].actor.gameObject.SetActive(ShowsEnemyAt(cell));

        internal void PresentCrateArrival(Vector2Int cell) => crate.gameObject.SetActive(IsPresented(cell));

        internal void PresentTrap(Vector2Int cell, bool placed)
        {
            if (SupportsTraps)
                placedTraps.SetTile((Vector3Int)cell, placed && IsPresented(cell) ? placedTrapTile : null);
        }

        internal void PresentWarning(int index, Vector2Int[] cells)
        {
            if (cells.Length > 0)
                renderedWarnings[index] = cells;
            else
                renderedWarnings.Remove(index);
            DrawWarnings();
        }

        private void DrawWarnings()
        {
            warning.ClearAllTiles();
            foreach (IReadOnlyList<Vector2Int> cells in renderedWarnings.Values)
                foreach (Vector2Int cell in cells)
                    if (!hideUndiscoveredWarnings || IsPresented(cell))
                        warning.SetTile((Vector3Int)cell, warningTile);
        }

        public void DrawOverlays(IEnumerable<Vector2Int> targets, IEnumerable<Vector2Int> route,
            IEnumerable<Vector2Int> pressArea, IEnumerable<Vector2Int> inspectionArea)
        {
            aim.ClearAllTiles();
            if (route != null && routeTile != null)
                foreach (Vector2Int step in route)
                    aim.SetTile((Vector3Int)step, routeTile);
            if (pressArea != null && pressAreaTile != null)
                foreach (Vector2Int cell in pressArea)
                    aim.SetTile((Vector3Int)cell, pressAreaTile);
            if (inspectionArea != null && pressAreaTile != null)
                foreach (Vector2Int cell in inspectionArea)
                    aim.SetTile((Vector3Int)cell, pressAreaTile);
            foreach (Vector2Int target in targets)
                aim.SetTile((Vector3Int)target, aimTile);
        }

        private void UpdateFog(FloorProgress progress)
        {
            var revealed = (progress.discoveredRooms, progress.refugeVisited);
            if (renderedDiscovery == revealed)
                return;
            using var sample = FogUpdateMarker.Auto();
            if (!renderedDiscovery.HasValue)
                fog.ClearAllTiles();
            changedFogCells.Clear();
            changedFogTiles.Clear();
            foreach (Vector3Int cell in ground.cellBounds.allPositionsWithin)
            {
                bool covered = !IsDiscovered(progress, (Vector2Int)cell) && ground.HasTile(cell) &&
                    !IsExposedBorder(progress, (Vector2Int)cell);
                if (!(covered ? coveredCells.Add(cell) : coveredCells.Remove(cell)))
                    continue;
                changedFogCells.Add(cell);
                changedFogTiles.Add(covered ? fogTile : null);
            }
            if (changedFogCells.Count > 0)
                fog.SetTiles(changedFogCells.ToArray(), changedFogTiles.ToArray());
            renderedDiscovery = revealed;
        }

        public bool IsExposedBorder(FloorProgress progress, Vector2Int cell)
        {
            foreach (Vector2Int direction in Cardinal)
            {
                Vector2Int adjacent = cell + direction;
                if (!Blocks(adjacent) && IsDiscovered(progress, adjacent))
                    return true;
            }
            if (!obstacles.HasTile((Vector3Int)cell))
                return false;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                {
                    var diagonal = cell + new Vector2Int(x, y);
                    if (!Blocks(diagonal) && IsDiscovered(progress, diagonal) &&
                        (!Blocks(cell + new Vector2Int(x, 0)) || !Blocks(cell + new Vector2Int(0, y))))
                        return true;
                }
            return false;
        }

        public bool IsDiscovered(FloorProgress progress, Vector2Int cell) => IsDiscovered(progress.discoveredRooms, progress.refugeVisited, cell);

        private bool IsDiscovered(int rooms, bool visitedRefuge, Vector2Int cell)
        {
            int room = DiscoveryMask(cell);
            return room == 0 || (rooms & room) != 0 || (visitedRefuge && InRefuge(cell));
        }

        private void RedrawMechanisms(FloorProgress progress, bool showLootBags)
        {
            if (!HasMechanisms)
                return;

            FloorMechanisms mechanisms = progress.mechanisms;
            bool active = mechanisms != null;
            crate.gameObject.SetActive(active && IsDiscovered(progress, mechanisms.crate));
            crateSwitch.gameObject.SetActive(active && IsDiscovered(progress, CrateSwitch.Value));
            dropPlate.gameObject.SetActive(active && IsDiscovered(progress, DropPlate.Value));
            trapSupply.gameObject.SetActive(!showLootBags && active && !mechanisms.supplyTaken && IsDiscovered(progress, TrapSupply.Value));
            decoySupply.gameObject.SetActive(!showLootBags && active && !mechanisms.decoyTaken && IsDiscovered(progress, DecoySupply.Value));
            if (recoverySupply != null)
                recoverySupply.gameObject.SetActive(!showLootBags && active && !mechanisms.recoveryTaken && IsDiscovered(progress, RecoverySupply.Value));
            if (powderSupply != null)
                powderSupply.gameObject.SetActive(!showLootBags && active && !mechanisms.powderTaken && IsDiscovered(progress, PowderSupply.Value));
            if (!active)
                return;

            crate.position = Center(mechanisms.crate);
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
