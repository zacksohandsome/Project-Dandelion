using System;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Dandelion.Expedition
{
    [CreateAssetMenu(menuName = "Dandelion/Cargo district")]
    public sealed class DistrictDefinition : ScriptableObject
    {
        public const int MaximumFloors = 16;
        public CargoDistrict district;
        [Tooltip("Background music used throughout this district.")]
        public AudioClip backgroundMusic;
        [Tooltip("Default floor tile. Individual floors and rooms can override this tile.")]
        public TileBase ground;
        [Tooltip("Tile used to close the outer edge of each floor.")]
        public TileBase wall;
        [Tooltip("Optional corridor tile. Uses the active floor tile when unassigned.")]
        public TileBase corridor;
        [Tooltip("Optional traversable threshold tile.")]
        public TileBase door;
        [Tooltip("Optional blocking prop tile for obstacles specified by room coordinates.")]
        public TileBase prop;
        public DistrictTerrain terrain;
        [Tooltip("When enabled the district must have explicit corridor, threshold and prop artwork.")]
        public bool requireThemedTiles;
        [Tooltip("Tiles reserved for this district. Tiles absent from all district-only lists can be shared.")]
        public TileBase[] districtOnlyTiles = Array.Empty<TileBase>();
        [Tooltip("Tint used on the floor and corridor layers.")]
        public Color groundTint = Color.white;
        [Tooltip("Tint used on walls and barriers.")]
        public Color wallTint = Color.white;
        [Tooltip("Ordered floors, from arrival to evacuation. Supports 1 to 16 floors.")]
        public DistrictFloorDefinition[] floors = Array.Empty<DistrictFloorDefinition>();

        public static DistrictDefinition Load(CargoDistrict district) =>
            Resources.Load<DistrictDefinition>($"Districts/{district}");
    }

    [Serializable]
    public sealed class DistrictFloorDefinition
    {
        public const int MaximumRooms = 30;
        [Tooltip("Maximum floor width and height in cells, including the outer wall. Each axis supports 5 to 128 cells.")]
        public Vector2Int maximumSize = new(40, 30);
        [Tooltip("Rooms are placed in this order. The first room contains the player spawn. Supports up to 30 rooms.")]
        public DistrictRoomDefinition[] rooms = Array.Empty<DistrictRoomDefinition>();
        [Tooltip("Maximum number of extra corridors between rooms after the main route. Defaults to zero.")]
        [Min(0)] public int extraConnections;
        [Tooltip("Optional floor and corridor tile override.")]
        public TileBase ground;
        public TileBase wall;
        public TileBase corridor;
        public TileBase door;
        public TileBase prop;
        [Tooltip("Place the lift or evacuation point in the boss room. Otherwise choose an ordinary room.")]
        public bool exitInBossRoom;
        [Tooltip("Optional supply counter settings. The shop marker chooses its location.")]
        public DistrictShop shop;
        [Tooltip("Total enemies per kind and difficulty. Fixed room spawns count toward these totals. Boss-room spawns are counted separately.")]
        public DistrictEnemyTotal[] enemyTotals = Array.Empty<DistrictEnemyTotal>();
        [Tooltip("Total cargo stacks scattered across ordinary rooms. Fixed room stacks count toward these totals.")]
        public DistrictLootTotal[] lootTotals = Array.Empty<DistrictLootTotal>();
    }

    [Serializable]
    public sealed class DistrictRoomDefinition
    {
        [Tooltip("Door sign shown on the expedition map.")]
        public string sign;
        [Tooltip("Optional one-based index of the earlier room this room connects to. Zero connects to the previous room.")]
        [Min(0)] public int connectFrom;
        [Tooltip("Room width and height in cells. A room containing a two-by-two enemy needs at least four by four cells.")]
        public Vector2Int size = new(5, 5);
        [Tooltip("Optional tile override for this room.")]
        public TileBase ground;
        public TileBase wall;
        public TileBase door;
        public TileBase prop;
        [Tooltip("Optional hand-authored room prefab. Its floor and blocked cells define this room inside Size.")]
        public DistrictRoomTemplate template;
        [Tooltip("Use the current floor style on the prefab cells marked Replaceable Floor.")]
        public bool restyleTemplateGround;
        [Tooltip("Only the main route enters this room. Players cannot backtrack after entering.")]
        public bool bossRoom;
        [Tooltip("Optional local perimeter cells that corridors may connect to. With no entries, any unblocked perimeter cell is allowed.")]
        public Vector2Int[] entrances = Array.Empty<Vector2Int>();
        [Tooltip("Optional blocked local cells, relative to the lower-left corner of the room.")]
        public Vector2Int[] obstacles = Array.Empty<Vector2Int>();
        [Tooltip("Optional fixed enemy spawns in local room coordinates.")]
        public DistrictEnemySpawn[] enemies = Array.Empty<DistrictEnemySpawn>();
        [Tooltip("Optional safe area in local cells. Set width and height to zero to omit it.")]
        public RectInt refuge;
        [Tooltip("Interaction and supply positions in local cells. Each marker can appear once per floor.")]
        public DistrictMarker[] markers = Array.Empty<DistrictMarker>();
        [Tooltip("Fixed cargo stacks at local room coordinates.")]
        public DistrictLootSpawn[] loot = Array.Empty<DistrictLootSpawn>();
        [Tooltip("Local cells with permanent ice.")]
        public Vector2Int[] ice = Array.Empty<Vector2Int>();
        [Tooltip("Local conveyor cells. The initial direction is east.")]
        public Vector2Int[] conveyor = Array.Empty<Vector2Int>();
    }

    public enum DistrictMarkerKind
    {
        Shop, Researcher, Vouchers, Lever, Press, Crate, PressureSwitch, DropPlate, Trap, Decoy, Recovery, Powder
    }

    [Serializable]
    public sealed class DistrictMarker
    {
        public DistrictMarkerKind kind;
        public Vector2Int cell;
    }

    [Serializable]
    public sealed class DistrictShop
    {
        public bool enabled;
        public ServiceRole attendant;
        [Tooltip("The shop sells an item when quantity is positive. At zero it sells first aid.")]
        public CargoKind item;
        [Min(0)] public int quantity;
        [Min(0)] public int voucherPrice = 4;
        [Min(1)] public int recovery = 3;
        [Tooltip("Optional additional products with a quantity and price per purchase.")]
        public RegionalSupply[] additionalStock = Array.Empty<RegionalSupply>();

        public bool IsValid() => Enum.IsDefined(typeof(ServiceRole), attendant) &&
            (quantity == 0 || (ItemCatalog.IsCargo(item) && item != CargoKind.Gear)) &&
            quantity is >= 0 and <= CargoStack.MaximumStoredQuantity && voucherPrice >= 0 && recovery > 0 &&
            (additionalStock == null || Array.TrueForAll(additionalStock, stock => stock.item != CargoKind.Gear &&
                ItemCatalog.IsCargo(stock.item) && stock.quantity is > 0 and <= CargoStack.MaximumStoredQuantity &&
                stock.voucherCost >= 0));
    }

    [Serializable]
    public sealed class DistrictEnemySpawn
    {
        public EnemyKind kind;
        [Tooltip("Lower-left cell of the enemy footprint in room coordinates.")]
        public Vector2Int cell;
        [Tooltip("Spawn only on Hard difficulty.")]
        public bool hardOnly;
    }

    [Serializable]
    public sealed class DistrictEnemyTotal
    {
        public EnemyKind kind;
        public bool hardOnly;
        [Min(0)] public int count;
    }

    [Serializable]
    public sealed class DistrictLootSpawn
    {
        public CargoKind kind;
        public Vector2Int cell;
        [Min(1)] public int quantity = 1;

        public bool IsValid() => kind != CargoKind.Gear && ItemCatalog.IsCargo(kind) &&
            quantity is > 0 and <= CargoStack.MaximumStoredQuantity;
    }

    [Serializable]
    public sealed class DistrictLootTotal
    {
        public CargoKind kind;
        [Min(0)] public int stacks;
        [Min(1)] public int quantityPerStack = 1;
    }
}
