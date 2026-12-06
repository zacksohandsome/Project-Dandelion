using System;
using System.Collections.Generic;
using Dandelion.Prototype;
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
        private ExpeditionAimOverlay aimGeometry;
        private ExpeditionAimOverlay conveyorGeometry;
        private HashSet<Vector2Int> paintedIce = new();
        private HashSet<Vector2Int> visibleIce = new();
        private readonly HashSet<Vector2Int> terrainIce = new();
        private IEnumerable<Vector2Int> trapWarning = Array.Empty<Vector2Int>();
        private EnemyTuning[] appearances;
        private SpriteRenderer[] appearanceRenderers;
        private SpriteRenderer timedTrapMarker;
        private Vector2Int[] generatedDoors = Array.Empty<Vector2Int>();
        private Vector2Int? gateCell;
        private Vector2Int gateExteriorDirection;
        private Tilemap gateLayer;
        private TileBase openGateTile;
        private TileBase closedGateTile;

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
        internal bool ReservesDropCell(Vector2Int cell) => cell == Exit || cell == Shop || cell == Researcher ||
            cell == Vouchers || cell == HeavySwitch || cell == CrateSwitch || cell == DropPlate ||
            cell == TrapSupply || cell == DecoySupply || cell == RecoverySupply || cell == PowderSupply ||
            cell == gateCell || SignAt(cell, cell, exact: true) >= 0;
        public bool HasMechanisms => crate != null && crateSwitch != null && dropPlate != null;
        public bool SupportsTraps => placedTraps != null && placedTrapTile != null;
        public ExpeditionEnemyPlacement[] Enemies => enemyPlacements;
        public bool HasBossArea => bossArea.width > 0 && bossArea.height > 0;
        public BoundsInt GroundBounds => ground.cellBounds;
        public int RoomCount => Math.Min(rooms.Length, roomSigns.Length);

        public bool HasGround(Vector2Int cell) => ground.HasTile((Vector3Int)cell);
        public bool Blocks(Vector2Int cell) => !HasGround(cell) || obstacles.HasTile((Vector3Int)cell);
        public bool InBossArea(Vector2Int cell) => bossArea.Contains(cell);
        public bool HasOneWayGate => gateCell.HasValue;
        public bool AtOneWayEntrance(Vector2Int cell) => gateCell is Vector2Int entrance &&
            !InBossArea(cell) && GridGeometry.Distance(cell, entrance) == 1 && GridGeometry.CanStep(cell, entrance, Blocks);

        // 模擬封住候選格，逐一檢查整個首領房邊界，包含共用同一套走格規則的斜角。
        internal static Vector2Int? FindOneWayGate(RectInt area, IEnumerable<Vector2Int> candidates, Func<Vector2Int, bool> blocks)
        {
            if (area.width <= 0 || area.height <= 0)
                return null;
            Vector2Int? found = null;
            foreach (Vector2Int candidate in candidates)
            {
                if (!area.Contains(candidate) || blocks(candidate) ||
                    !Array.Exists(Cardinal, direction => !area.Contains(candidate + direction) && !blocks(candidate + direction)))
                    continue;
                bool sealedRoom = true;
                bool Sealed(Vector2Int cell) => cell == candidate || blocks(cell);
                foreach (Vector2Int inside in area.allPositionsWithin)
                {
                    if (Sealed(inside))
                        continue;
                    for (int x = -1; x <= 1 && sealedRoom; x++)
                    {
                        for (int y = -1; y <= 1 && sealedRoom; y++)
                        {
                            Vector2Int outside = inside + new Vector2Int(x, y);
                            if (!area.Contains(outside) && !Sealed(outside) && GridGeometry.CanStep(outside, inside, Sealed))
                                sealedRoom = false;
                        }
                    }
                    if (!sealedRoom)
                        break;
                }
                if (!sealedRoom)
                    continue;
                if (found.HasValue)
                    return null;
                found = candidate;
            }
            return found;
        }
        public bool InRefuge(Vector2Int cell) => refuge.Contains(cell);
        public Vector2Int Cell(Transform marker) => Cell(marker.position);
        public Vector2Int Cell(Vector3 world) => (Vector2Int)GetComponent<Grid>().WorldToCell(world);
        public Vector3 Center(Vector2Int cell) => GetComponent<Grid>().GetCellCenterWorld((Vector3Int)cell);
        internal Transform CrateActor => crate;
        private ExpeditionTuning generatedTuning;

        internal static ExpeditionBoard InstantiateGenerated(ExpeditionBoard template, DistrictFloorLayout layout,
            DistrictDefinition district, int floorIndex, IReadOnlyList<ExpeditionBoard> sources, ExpeditionTuning tuning)
        {
            ExpeditionBoard board = Instantiate(template, template.transform.parent);
            board.gameObject.SetActive(false);
            board.name = $"Generated floor {floorIndex + 1}";
            board.ApplyGeneratedLayout(layout, district, floorIndex, sources);
            board.generatedTuning = tuning;
            board.InitialiseAppearances(tuning);
            return board;
        }

        private void InitialiseAppearances(ExpeditionTuning tuning)
        {
            if (tuning == null)
                return;
            appearances = new EnemyTuning[enemyPlacements.Length];
            appearanceRenderers = new SpriteRenderer[enemyPlacements.Length];
            for (int index = 0; index < enemyPlacements.Length; index++)
            {
                ExpeditionEnemyPlacement enemy = enemyPlacements[index];
                EnemyTuning appearance = tuning.ForEnemy(enemy.kind);
                if (appearance == null || appearance.idleSprite == null)
                    continue;
                var oldRenderers = enemy.actor.GetComponentsInChildren<SpriteRenderer>(true);
                var visual = new GameObject("District enemy sprite", typeof(SpriteRenderer));
                visual.transform.SetParent(enemy.actor, false);
                SpriteRenderer renderer = visual.GetComponent<SpriteRenderer>();
                if (oldRenderers.Length > 0)
                {
                    renderer.sortingLayerID = oldRenderers[0].sortingLayerID;
                    renderer.sortingOrder = oldRenderers[0].sortingOrder;
                }
                foreach (SpriteRenderer old in oldRenderers)
                    old.enabled = false;
                appearances[index] = appearance;
                appearanceRenderers[index] = renderer;
                PresentEnemyAppearance(index, ActorMotion.None, Vector2Int.zero);
            }
        }

        internal void PresentEnemyAppearance(int index, ActorMotion motion, Vector2Int heading, bool disguised = false)
        {
            if (appearanceRenderers == null || index < 0 || appearanceRenderers[index] == null)
                return;
            SpriteRenderer renderer = appearanceRenderers[index];
            EnemyTuning appearance = appearances[index];
            Sprite sprite = motion switch
            {
                ActorMotion.Windup when appearance.warnLeft != null => appearance.warnLeft,
                ActorMotion.Recover when appearance.actLeft != null => appearance.actLeft,
                _ => appearance.idleSprite
            };
            if (disguised)
                sprite = ItemCatalog.Current.Icon(CargoKind.CounterfeitRecoveryPotion);
            renderer.flipX = heading.x > 0 && sprite != appearance.idleSprite;
            renderer.sprite = sprite;
            if (sprite != null)
            {
                float size = disguised ? .56f : ExpeditionTurns.IsBoss(enemyPlacements[index].kind) ? 1.46f : .96f;
                renderer.transform.localScale = Vector3.one * (size / Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y));
                renderer.transform.localPosition = new Vector3(0, .10f, 0);
            }
        }

        private void ApplyGeneratedLayout(DistrictFloorLayout layout, DistrictDefinition district, int floorIndex,
            IReadOnlyList<ExpeditionBoard> sources)
        {
            DistrictFloorDefinition style = floorIndex < district.floors.Length ? district.floors[floorIndex] : null;
            TileBase floorTile = style != null && style.ground != null ? style.ground : district.ground;
            TileBase wallTile = style != null && style.wall != null ? style.wall : district.wall;
            TileBase corridorTile = style != null && style.corridor != null ? style.corridor :
                district.corridor != null ? district.corridor : floorTile;
            ground.ClearAllTiles();
            obstacles.ClearAllTiles();
            ground.color = district.groundTint;
            obstacles.color = district.wallTint;
            foreach (Vector2Int cell in layout.walkable)
                ground.SetTile((Vector3Int)cell, Array.Exists(layout.rooms, room => room.Contains(cell)) ? floorTile : corridorTile);
            foreach (Vector2Int cell in layout.walls)
            {
                ground.SetTile((Vector3Int)cell, floorTile);
                obstacles.SetTile((Vector3Int)cell, wallTile);
            }
            ApplyRoomTiles(layout, style, floorTile, district);
            ApplyTerrainConnections(layout, district, floorTile, wallTile);
            ground.CompressBounds();
            obstacles.CompressBounds();

            rooms = layout.rooms;
            generatedDoors = layout.doorCells ?? Array.Empty<Vector2Int>();
            roomSigns = layout.signs;
            bossArea = layout.bossRoom < 0 ? default : rooms[layout.bossRoom];
            gateCell = FindOneWayGate(bossArea, generatedDoors, Blocks);
            if (gateCell is Vector2Int opening && district.terrain != null)
            {
                gateExteriorDirection = Array.Find(Cardinal, step => !InBossArea(opening + step) && !Blocks(opening + step));
                openGateTile = district.terrain.OpenGate;
                closedGateTile = district.terrain.ClosedGate;
                gateLayer = CreateFloorDecals("One-way gate");
            }
            refuge = layout.refuge;
            refugeShieldCell = refuge.min;
            if (refuge.width > 0 && refugeFloor == null)
            {
                Transform decal = PlaceMarker(null, refuge.min, sources, board =>
                    board.refugeFloor != null ? board.refugeFloor.transform : null);
                if (decal != null)
                    refugeFloor = decal.GetComponent<SpriteRenderer>();
            }
            entry.position = Center(layout.entry);
            exit.position = Center(layout.exit);
            Transform signs = transform.Find("Door signs");
            if (signs != null)
                signs.gameObject.SetActive(false);

            vouchers = PlaceMarker(vouchers, layout.Marker(DistrictMarkerKind.Vouchers), sources, board => board.vouchers);
            shop = PlaceMarker(shop, layout.Marker(DistrictMarkerKind.Shop), sources, board => board.shop);
            researcher = PlaceMarker(researcher, layout.Marker(DistrictMarkerKind.Researcher), sources, board => board.researcher);
            heavySwitch = PlaceMarker(heavySwitch, layout.Marker(DistrictMarkerKind.Lever), sources, board => board.heavySwitch);
            hazard = PlaceMarker(hazard, layout.Marker(DistrictMarkerKind.Press), sources, board => board.hazard);
            crate = PlaceMarker(crate, layout.Marker(DistrictMarkerKind.Crate), sources, board => board.crate);
            crateSwitch = PlaceMarker(crateSwitch, layout.Marker(DistrictMarkerKind.PressureSwitch), sources, board => board.crateSwitch);
            dropPlate = PlaceMarker(dropPlate, layout.Marker(DistrictMarkerKind.DropPlate), sources, board => board.dropPlate);
            trapSupply = PlaceMarker(trapSupply, layout.Marker(DistrictMarkerKind.Trap), sources, board => board.trapSupply);
            decoySupply = PlaceMarker(decoySupply, layout.Marker(DistrictMarkerKind.Decoy), sources, board => board.decoySupply);
            recoverySupply = PlaceMarker(recoverySupply, layout.Marker(DistrictMarkerKind.Recovery), sources, board => board.recoverySupply);
            powderSupply = PlaceMarker(powderSupply, layout.Marker(DistrictMarkerKind.Powder), sources, board => board.powderSupply);

            foreach (ExpeditionEnemyPlacement placement in enemyPlacements)
                placement.actor.gameObject.SetActive(false);
            enemyPlacements = Array.ConvertAll(layout.enemies, enemy => new ExpeditionEnemyPlacement
            {
                kind = enemy.kind,
                hardOnly = enemy.hardOnly,
                actor = PlaceMarker(null, enemy.cell, sources,
                    board => Array.Find(board.enemyPlacements, placement => placement.kind == VisualReference(enemy.kind))?.actor),
                patrol = GeneratedPatrol(layout, enemy)
            });
            foreach (ExpeditionEnemyPlacement placement in enemyPlacements)
            {
                if (placement.kind == VisualReference(placement.kind))
                    continue;
                foreach (SpriteRenderer sprite in placement.actor.GetComponentsInChildren<SpriteRenderer>(true))
                    sprite.color *= placement.kind switch
                    {
                        EnemyKind.FittingSeal or EnemyKind.JokeVendor or EnemyKind.FreezerKing => new Color(.57f, .89f, 1f),
                        EnemyKind.RepairSpider or EnemyKind.SortingMainframe => new Color(1f, .78f, .48f),
                        _ => new Color(.92f, .62f, 1f)
                    };
            }
            RememberSpawnCells();
        }

        private void ApplyTerrainConnections(DistrictFloorLayout layout, DistrictDefinition district, TileBase floorTile,
            TileBase wallTile)
        {
            DistrictTerrain terrain = district.terrain;
            if (terrain == null)
                return;
            var wall = new HashSet<Vector2Int>(layout.walls);
            var doors = new HashSet<Vector2Int>(layout.doorCells ?? Array.Empty<Vector2Int>());
            Tilemap decals = terrain.HasContinuousFloor ? CreateFloorDecals("Floor wear") : null;
            foreach (Vector2Int cell in layout.walkable)
            {
                var tileCell = (Vector3Int)cell;
                // 出入口直接接續地坪，樓層的單向通行由房間邊界判定。
                if (terrain.HasContinuousFloor)
                {
                    ground.SetTile(tileCell, terrain.ContinuousFloorAt(cell));
                    int edge = DistrictTerrain.Connections(cell, side => obstacles.HasTile((Vector3Int)side), checkCorners: false);
                    decals.SetTile(tileCell, terrain.EdgeWear(edge));
                }
                else if (doors.Contains(cell) || ground.GetTile(tileCell) == floorTile || ground.GetTile(tileCell) == district.ground)
                    ground.SetTile(tileCell, terrain.FloorAt(cell));
            }
            foreach (Vector2Int cell in layout.walls)
            {
                var tileCell = (Vector3Int)cell;
                if (obstacles.GetTile(tileCell) == wallTile)
                    obstacles.SetTile(tileCell, terrain.Wall(DistrictTerrain.Connections(cell, wall.Contains, checkCorners: true)));
            }
        }

        // 場景生成貼花與地板分層，保持原本的牆壁、迷霧和警告圖層。
        private Tilemap CreateFloorDecals(string layerName)
        {
            var layer = new GameObject(layerName, typeof(Tilemap), typeof(TilemapRenderer));
            layer.transform.SetParent(ground.transform.parent, false);
            layer.transform.localPosition = ground.transform.localPosition;
            var renderer = layer.GetComponent<TilemapRenderer>();
            var reference = ground.GetComponent<TilemapRenderer>();
            renderer.sortingLayerID = reference.sortingLayerID;
            renderer.sortingOrder = reference.sortingOrder + 1;
            return layer.GetComponent<Tilemap>();
        }

        private static EnemyKind VisualReference(EnemyKind enemy) => enemy switch
        {
            EnemyKind.RepairSpider => EnemyKind.Chicken,
            EnemyKind.SortingMainframe or EnemyKind.JokeVendor => EnemyKind.PalletTug,
            EnemyKind.FittingSeal => EnemyKind.Shawarma,
            EnemyKind.FreezerKing or EnemyKind.SecondReturnCabinet => EnemyKind.GiantShawarma,
            EnemyKind.ReverseExitLight => EnemyKind.PalletTug,
            EnemyKind.UncountedMannequin or EnemyKind.UnclaimedParcel => EnemyKind.Shawarma,
            _ => ItemCatalog.IsAuthored((int)enemy) ? EnemyKind.Chicken : enemy
        };

        private static Vector2Int[] GeneratedPatrol(DistrictFloorLayout layout, DistrictEnemySpawn enemy)
        {
            if (ExpeditionTurns.IsBoss(enemy.kind) || enemy.kind == EnemyKind.TestRobot)
                return Array.Empty<Vector2Int>();
            RectInt room = Array.Find(layout.rooms, area => area.Contains(enemy.cell));
            foreach (Vector2Int direction in Cardinal)
            {
                Vector2Int next = enemy.cell + direction;
                if (room.Contains(next) && Array.IndexOf(layout.walkable, next) >= 0 && !layout.refuge.Contains(next))
                    return new[] { enemy.cell, next };
            }
            return Array.Empty<Vector2Int>();
        }

        private void ApplyRoomTiles(DistrictFloorLayout layout, DistrictFloorDefinition style, TileBase floorTile,
            DistrictDefinition district)
        {
            var doorCells = new HashSet<Vector2Int>(layout.doorCells ?? Array.Empty<Vector2Int>());
            TileBase floorProp = style != null && style.prop != null ? style.prop : district.prop;
            for (int index = 0; index < layout.rooms.Length && index < (style?.rooms?.Length ?? 0); index++)
            {
                DistrictRoomDefinition definition = style.rooms[index];
                if (definition == null)
                    continue;
                RectInt area = layout.rooms[index];
                TileBase roomTile = definition.ground != null ? definition.ground : floorTile;
                TileBase roomProp = definition.prop != null ? definition.prop : floorProp;
                DistrictRoomTemplate template = definition.template;
                if (template != null && template.ground == null)
                    template = null;
                var replaceable = new HashSet<Vector2Int>(template != null
                    ? template.replaceableFloor ?? Array.Empty<Vector2Int>() : Array.Empty<Vector2Int>());
                foreach (Vector2Int cell in area.allPositionsWithin)
                {
                    var tileCell = (Vector3Int)cell;
                    if (!ground.HasTile(tileCell))
                        continue;
                    Vector2Int local = cell - area.min;
                    TileBase oldFloor = template != null ? template.GroundAt(local) : null;
                    if (oldFloor != null && !doorCells.Contains(cell) &&
                        !(definition.restyleTemplateGround && replaceable.Contains(local)))
                        ground.SetTile(tileCell, oldFloor);
                    else
                        ground.SetTile(tileCell, roomTile);
                    if (obstacles.HasTile(tileCell))
                    {
                        TileBase authored = template != null ? template.ObstacleAt(local) : null;
                        if (authored != null)
                            obstacles.SetTile(tileCell, authored);
                        else if (roomProp != null)
                            obstacles.SetTile(tileCell, roomProp);
                        else if (definition.wall != null)
                            obstacles.SetTile(tileCell, definition.wall);
                    }
                }
            }
        }

        private Transform PlaceMarker(Transform current, Vector2Int? cell, IReadOnlyList<ExpeditionBoard> sources,
            Func<ExpeditionBoard, Transform> sourceMarker)
        {
            if (!cell.HasValue)
            {
                if (current != null)
                    current.gameObject.SetActive(false);
                return null;
            }

            if (current == null)
                foreach (ExpeditionBoard board in sources)
                {
                    Transform visual = sourceMarker(board);
                    if (visual == null)
                        continue;
                    current = Instantiate(visual, transform);
                    break;
                }
            if (current != null)
            {
                current.position = Center(cell.Value);
                current.gameObject.SetActive(true);
            }
            return current;
        }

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
                for (int index = 0; generatedDoors.Length == 0 && index < RoomCount; index++)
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
            if (generatedDoors.Length > 0)
                return -1;
            Transform signs = transform.Find("Door signs");
            if (signs == null || !signs.gameObject.activeSelf)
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
            IEnumerable<Vector2Int> inspectionArea = null, bool showSafeArea = false, IEnumerable<Vector2Int> trapWarning = null)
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
            this.trapWarning = trapWarning ?? Array.Empty<Vector2Int>();
            UpdateFog(progress);
            renderedWarnings.Clear();
            foreach (EnemyProgress enemy in progress.enemies)
            {
                PresentEnemy(enemy, syncPosition: true);
                if (enemy.warning.Count > 0)
                    renderedWarnings.Add(enemy.placement, enemy.warning.ToArray());
            }
            DrawOverlays(targets, route, pressArea, inspectionArea);
            DrawOneWayGate(progress);
            DrawWarnings();
            DrawTimedTrapMarker(progress.timedTrap);
        }

        private void DrawOneWayGate(FloorProgress progress)
        {
            if (gateLayer == null || gateCell is not Vector2Int entrance)
                return;
            bool discovered = IsDiscovered(progress, entrance) || IsDiscovered(progress, entrance + gateExteriorDirection);
            TileBase tile = discovered ? (progress.enteredBossArea ? closedGateTile : openGateTile) : null;
            Vector3Int cell = (Vector3Int)entrance;
            if (gateLayer.GetTile(cell) == tile)
                return;
            gateLayer.SetTile(cell, tile);
            if (tile == null)
                return;
            gateLayer.RemoveTileFlags(cell, TileFlags.LockTransform);
            float angle = Vector2.SignedAngle(Vector2.down, gateExteriorDirection);
            gateLayer.SetTransformMatrix(cell, Matrix4x4.Rotate(Quaternion.Euler(0, 0, angle)));
        }

        private void DrawTimedTrapMarker(TimedFieldTrap trap)
        {
            if (trap == null || !IsPresented(trap.cell))
            {
                if (timedTrapMarker != null)
                    timedTrapMarker.enabled = false;
                return;
            }
            Sprite sprite = ItemCatalog.Current.Icon(trap.source);
            if (sprite == null)
                return;
            if (timedTrapMarker == null)
            {
                var marker = new GameObject("Armed return stamp", typeof(SpriteRenderer));
                marker.transform.SetParent(transform, false);
                timedTrapMarker = marker.GetComponent<SpriteRenderer>();
                TilemapRenderer warningRenderer = warning.GetComponent<TilemapRenderer>();
                timedTrapMarker.sortingLayerID = warningRenderer.sortingLayerID;
                timedTrapMarker.sortingOrder = warningRenderer.sortingOrder + 1;
            }
            timedTrapMarker.sprite = sprite;
            timedTrapMarker.transform.position = Center(trap.cell);
            timedTrapMarker.transform.localScale = Vector3.one * (.44f / Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y));
            timedTrapMarker.enabled = true;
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
                arrival.enemies.Add(new EnemyProgress
                {
                    kind = enemy.kind,
                    placement = enemy.placement,
                    position = enemy.position,
                    health = enemy.health,
                    specialPhase = enemy.specialPhase,
                    recovering = enemy.recovering,
                    revealed = enemy.revealed
                });
            return arrival;
        }

        internal void PresentDiscovery(FloorProgress arrival, bool showLootBags, bool showSafeArea)
        {
            showRefuge = showSafeArea;
            UpdateRefugeLandmark();
            UpdateFog(arrival);
            RedrawMechanisms(arrival, showLootBags);
            foreach (EnemyProgress enemy in arrival.enemies)
                PresentEnemy(enemy, syncPosition: false);
            UpdateIcePaint();
            DrawWarnings();
        }

        private void PresentEnemy(EnemyProgress enemy, bool syncPosition)
        {
            Transform actor = enemyPlacements[enemy.placement].actor;
            bool visible = enemy.health > 0 && IsPresented(enemy.position);
            if (visible && (syncPosition || !actor.gameObject.activeSelf))
            {
                actor.position = EnemyCenter(enemy.placement, enemy.position);
                int phase = enemy.specialPhase;
                if (enemy.kind == EnemyKind.FreezerKing && enemy.recovering)
                    phase ^= 1;
                bool warning = syncPosition ? enemy.warning.Count > 0 : renderedWarnings.ContainsKey(enemy.placement);
                PresentEnemyAppearance(enemy.placement, warning ? ActorMotion.Windup :
                    enemy.recovering ? ActorMotion.Recover : ActorMotion.None, phase % 2 == 0 ? Vector2Int.left : Vector2Int.right,
                    enemy.kind == EnemyKind.UnclaimedParcel && !enemy.revealed);
            }
            if (actor.gameObject.activeSelf != visible)
                actor.gameObject.SetActive(visible);
        }

        internal bool IsPresented(Vector2Int cell) =>
            renderedDiscovery.HasValue && HasGround(cell) && !coveredCells.Contains((Vector3Int)cell);

        internal void ShowEnemyApproach(int index, Vector2Int cell, Vector2Int origin)
        {
            Transform actor = enemyPlacements[index].actor;
            if (actor.gameObject.activeSelf || !IsPresented(cell))
                return;
            // 迷霧內的步伐沒有動畫紀錄，進入可見格時從實際格子顯示。
            actor.position = EnemyCenter(index, IsPresented(origin) ? origin : cell);
            actor.gameObject.SetActive(true);
        }

        internal void PresentEnemyArrival(int index, Vector2Int cell) =>
            enemyPlacements[index].actor.gameObject.SetActive(IsPresented(cell));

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
            foreach (Vector2Int cell in trapWarning)
                if (!hideUndiscoveredWarnings || IsPresented(cell))
                    warning.SetTile((Vector3Int)cell, warningTile);
            foreach (IReadOnlyList<Vector2Int> cells in renderedWarnings.Values)
                foreach (Vector2Int cell in cells)
                    if (!hideUndiscoveredWarnings || IsPresented(cell))
                        warning.SetTile((Vector3Int)cell, warningTile);
        }

        internal void DrawAim(IEnumerable<Vector2Int> choices, Vector2Int? selection, IEnumerable<Vector2Int> affected)
        {
            if (choices == null)
            {
                aimGeometry?.Hide();
                return;
            }
            aimGeometry ??= new ExpeditionAimOverlay(aim, GetComponent<Grid>());
            aimGeometry.Draw(choices, selection, affected, cell => warning.HasTile((Vector3Int)cell));
        }

        internal void PresentTerrain(IEnumerable<Vector2Int> ice, IEnumerable<Vector2Int> conveyor, bool reversed)
        {
            terrainIce.Clear();
            terrainIce.UnionWith(ice);
            UpdateIcePaint();
            PresentConveyor(conveyor, reversed);
        }

        private static readonly ProfilerMarker IcePaintMarker = new("Dandelion.Terrain.IcePaint");

        private void UpdateIcePaint()
        {
            using var sample = IcePaintMarker.Auto();
            visibleIce.Clear();
            foreach (Vector2Int cell in terrainIce)
                if (IsPresented(cell))
                    visibleIce.Add(cell);
            foreach (Vector2Int cell in paintedIce)
                if (!visibleIce.Contains(cell))
                    PaintGround(cell, Color.white);
            foreach (Vector2Int cell in visibleIce)
                if (!paintedIce.Contains(cell))
                    PaintGround(cell, new Color(.56f, .85f, 1f));
            (paintedIce, visibleIce) = (visibleIce, paintedIce);
        }

        internal void PresentConveyor(IEnumerable<Vector2Int> conveyor, bool reversed, HashSet<Vector2Int> reversedSoFar = null)
        {
            var visibleConveyor = new List<Vector2Int>();
            foreach (Vector2Int cell in conveyor)
                if (IsPresented(cell))
                    visibleConveyor.Add(cell);
            if (visibleConveyor.Count == 0)
            {
                conveyorGeometry?.Hide();
                return;
            }
            conveyorGeometry ??= new ExpeditionAimOverlay(ground, GetComponent<Grid>());
            conveyorGeometry.DrawConveyors(visibleConveyor, reversed, reversedSoFar);
        }

        private void PaintGround(Vector2Int cell, Color color)
        {
            Vector3Int tile = (Vector3Int)cell;
            ground.RemoveTileFlags(tile, TileFlags.LockColor);
            ground.SetColor(tile, color);
        }

        private void OnDestroy()
        {
            aimGeometry?.Dispose();
            conveyorGeometry?.Dispose();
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
                bool covered = ground.HasTile(cell) && !IsVisible(progress, (Vector2Int)cell);
                if (!(covered ? coveredCells.Add(cell) : coveredCells.Remove(cell)))
                    continue;
                changedFogCells.Add(cell);
                changedFogTiles.Add(covered ? fogTile : null);
            }
            if (changedFogCells.Count > 0)
                fog.SetTiles(changedFogCells.ToArray(), changedFogTiles.ToArray());
            renderedDiscovery = revealed;
        }

        // 門口預先露出一圈地格。畫迷霧、敵人演出及游標辨識共用這個可見範圍。
        internal bool IsVisible(FloorProgress progress, Vector2Int cell) =>
            IsDiscovered(progress, cell) || IsExposedBorder(progress, cell);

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
            if (trapSupply != null)
                trapSupply.gameObject.SetActive(!showLootBags && active && !mechanisms.supplyTaken && IsDiscovered(progress, TrapSupply.Value));
            if (decoySupply != null)
                decoySupply.gameObject.SetActive(!showLootBags && active && !mechanisms.decoyTaken && IsDiscovered(progress, DecoySupply.Value));
            if (recoverySupply != null)
                recoverySupply.gameObject.SetActive(!showLootBags && active && !mechanisms.recoveryTaken && IsDiscovered(progress, RecoverySupply.Value));
            if (powderSupply != null)
                powderSupply.gameObject.SetActive(!showLootBags && active && !mechanisms.powderTaken && IsDiscovered(progress, PowderSupply.Value));
            if (!active)
                return;

            crate.position = Center(mechanisms.crate);
        }

        internal void PresentSidePress(Sprite sprite)
        {
            if (dropPlate == null || sprite == null)
                return;
            SpriteRenderer visual = dropPlate.GetComponentInChildren<SpriteRenderer>(true);
            if (visual != null)
                visual.sprite = sprite;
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
                int health = MaxEnemyHealth(placement.kind);
                progress.enemies.Add(new EnemyProgress
                {
                    kind = placement.kind,
                    placement = index,
                    position = position,
                    room = DiscoveryMask(position),
                    health = enabled ? health : 0,
                    maxHealth = health
                });
            }
            return progress;
        }

        private int MaxEnemyHealth(EnemyKind kind) =>
            generatedTuning != null ? generatedTuning.BaseEnemyHealth(kind) : Health(kind);

        public static int Health(EnemyKind kind) => kind switch
        {
            EnemyKind.GiantShawarma => 12,
            EnemyKind.TestRobot => 10,
            EnemyKind.PalletTug => 6,
            EnemyKind.SortingMainframe or EnemyKind.FreezerKing or EnemyKind.SecondReturnCabinet => 14,
            EnemyKind.RepairSpider or EnemyKind.JokeVendor or EnemyKind.UncountedMannequin => 6,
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
