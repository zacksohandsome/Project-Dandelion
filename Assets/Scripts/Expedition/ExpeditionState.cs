using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum ExpeditionDifficulty { Easy, Standard, Hard }
    public enum ExpeditionResult { Exploring, Evacuated, Defeated }
    public enum EnemyKind { Chicken, PalletTug, Shawarma, GiantShawarma, TestRobot }

    [Serializable]
    public sealed class ExpeditionState
    {
        public const int CurrentVersion = 3;
        public const int MaximumHealth = 10;
        public const int HistoryLimit = 80;

        public int version = CurrentVersion;
        public int seed;
        public int randomState;
        public ExpeditionDifficulty difficulty;
        public ExpeditionResult result;
        public int configuration;
        public CargoDistrict district;
        public int layoutRevision;
        public int mechanismsRevision;
        public int floor;
        public int turn;
        public Vector2Int player;
        public int health = MaximumHealth;
        public int vouchers;
        public int experience;
        public bool hasTrialDrink;
        public ResearchFormula researchFormula;
        public int slideTurns;
        public bool waitAttackReady;
        public int charmStacks;
        public int charmExpiryTurn;
        public bool bossDefeated;
        public bool bossToolTaken;
        public string dispatchId;
        [SerializeReference] public ExpeditionLoadout loadout;
        public List<FloorProgress> floors = new();
        public List<ExpeditionEvent> recentEvents = new();

        public int HealthLimit => loadout?.MaxHealth ?? MaximumHealth;
        public int Attack => loadout?.Attack ?? 2;
        public int Defense => loadout?.Defense ?? 0;

        public int Roll(int exclusiveMaximum) => DeterministicRoll.Next(ref randomState, exclusiveMaximum);

        public bool IsValid()
        {
            if (version != CurrentVersion || configuration is < 0 or > 1 || floor is < 0 or > 1 ||
                floors == null || floors.Count != 2 || turn < 0 || health < 0 || health > HealthLimit ||
                vouchers < 0 || experience < 0 || randomState == 0 || slideTurns < 0 ||
                !Enum.IsDefined(typeof(ExpeditionDifficulty), difficulty) || !Enum.IsDefined(typeof(ExpeditionResult), result) ||
                !Enum.IsDefined(typeof(CargoDistrict), district) || !Enum.IsDefined(typeof(ResearchFormula), researchFormula) ||
                layoutRevision is < 0 or > 1 ||
                mechanismsRevision is < 0 or > 1 || (mechanismsRevision != 0 && layoutRevision == 0) ||
                (district == CargoDistrict.Trial && layoutRevision != 0) || charmStacks is < 0 or > 8 || charmExpiryTurn < 0 ||
                (health == 0) != (result == ExpeditionResult.Defeated) ||
                (string.IsNullOrEmpty(dispatchId) != (loadout == null)) || (loadout != null && !loadout.IsValid()))
                return false;
            if (recentEvents != null && (recentEvents.Count > HistoryLimit || recentEvents.Exists(entry =>
                entry == null || entry.turn < 1 || entry.turn > turn || entry.floor is < 0 or > 1 || entry.damage < 0 ||
                !float.IsFinite(entry.multiplier) || entry.multiplier < 1f || !Enum.IsDefined(typeof(Dandelion.Prototype.RoomCue), entry.cue))))
                return false;

            foreach (FloorProgress progress in floors)
            {
                if (progress == null || progress.enemies == null || progress.discoveredRooms < 0 || progress.sightedRooms < 0)
                    return false;
                if ((mechanismsRevision == 0 && progress.mechanisms != null) ||
                    (progress.mechanisms != null && !progress.mechanisms.IsValid()))
                    return false;
                foreach (EnemyProgress enemy in progress.enemies)
                {
                    if (enemy == null || !Enum.IsDefined(typeof(EnemyKind), enemy.kind) || enemy.health < 0 || enemy.warning == null)
                        return false;
                }
            }
            return true;
        }
    }

    [Serializable]
    public sealed class FloorProgress
    {
        public List<EnemyProgress> enemies = new();
        public int discoveredRooms;
        public int sightedRooms;
        public bool voucherTaken;
        public bool clothTaken;
        public bool specialtyTaken;
        public bool trialTaken;
        public bool tradedSupplies;
        public bool heavyPressUsed;
        public bool enteredBossArea;
        [SerializeReference] public FloorMechanisms mechanisms;
    }

    [Serializable]
    public sealed class FloorMechanisms
    {
        public Vector2Int crate;
        public bool supplyTaken;
        public bool decoyTaken;
        public bool powderTaken;
        public List<Vector2Int> traps = new();

        public bool IsValid() => traps != null && new HashSet<Vector2Int>(traps).Count == traps.Count;
    }

    [Serializable]
    public sealed class EnemyProgress
    {
        public EnemyKind kind;
        public int placement;
        public Vector2Int position;
        public int health;
        public int room;
        public bool chasing;
        public Vector2Int lastSeen;
        public bool recovering;
        public bool lootTaken;
        public int patrolIndex;
        public int dazedUntilTurn;
        public Vector2Int warningOrigin;
        public List<Vector2Int> warning = new();
    }
}
