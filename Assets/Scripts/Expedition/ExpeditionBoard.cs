using System;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Dandelion.Expedition
{
    [RequireComponent(typeof(Grid))]
    public sealed class ExpeditionBoard : MonoBehaviour
    {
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
        [SerializeField] private RectInt bossArea;
        [SerializeField] private ExpeditionEnemyPlacement[] enemyPlacements;
        private Vector2Int[] spawnCells;

        public Vector2Int Entry => Cell(entry);
        public Vector2Int Exit => Cell(exit);
        public Vector2Int? Vouchers => OptionalCell(vouchers);
        public Vector2Int? Shop => OptionalCell(shop);
        public Vector2Int? Researcher => OptionalCell(researcher);
        public Vector2Int? HeavySwitch => OptionalCell(heavySwitch);
        public Vector2Int? Hazard => OptionalCell(hazard);
        public ExpeditionEnemyPlacement[] Enemies => enemyPlacements;
        public bool HasBossArea => bossArea.width > 0 && bossArea.height > 0;

        public bool Blocks(Vector2Int cell) => !ground.HasTile((Vector3Int)cell) || obstacles.HasTile((Vector3Int)cell);
        public bool InBossArea(Vector2Int cell) => bossArea.Contains(cell);
        public Vector2Int Cell(Transform marker) => (Vector2Int)GetComponent<Grid>().WorldToCell(marker.position);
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

        public void Redraw(FloorProgress progress, System.Collections.Generic.IEnumerable<Vector2Int> targets, bool hasSpecialty = false)
        {
            if (vouchers != null)
                vouchers.gameObject.SetActive(!progress.voucherTaken || (hasSpecialty && !progress.specialtyTaken));
            warning.ClearAllTiles();
            foreach (EnemyProgress enemy in progress.enemies)
            {
                Transform actor = enemyPlacements[enemy.placement].actor;
                if (enemy.health > 0)
                    actor.position = Center(enemy.position) + (enemy.kind == EnemyKind.TestRobot ? new Vector3(0.5f, 0.5f) : Vector3.zero);
                actor.gameObject.SetActive(enemy.health > 0 && (progress.discoveredRooms & DiscoveryMask(enemy.position)) != 0);
                foreach (Vector2Int cell in enemy.warning)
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

        public void RememberSpawnCells()
        {
            spawnCells = new Vector2Int[enemyPlacements.Length];
            for (int index = 0; index < enemyPlacements.Length; index++)
                spawnCells[index] = Cell(enemyPlacements[index].actor);
        }

        public FloorProgress NewProgress(ExpeditionDifficulty difficulty)
        {
            var progress = new FloorProgress();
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
    }
}
