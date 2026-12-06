using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum ExpeditionDifficulty { Easy, Standard, Hard }
    public enum ExpeditionResult { Exploring, Evacuated, Defeated }
    public enum EnemyKind
    {
        Chicken = 0, PalletTug = 1, Shawarma = 2, GiantShawarma = 3, TestRobot = 4,
        RepairSpider = 5, SortingMainframe = 6, FittingSeal = 7, JokeVendor = 8, FreezerKing = 9,
        ReverseExitLight = 10, UncountedMannequin = 11, UnclaimedParcel = 12, SecondReturnCabinet = 13
    }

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
        public DistrictFloorLayout[] generatedLayout;
        public int mechanismsRevision;
        public int floor;
        public int turn;
        public Vector2Int player;
        public int health = MaximumHealth;
        public int vouchers;
        public int experience;
        public bool hasTrialDrink;
        public bool sampleClaimed;
        public ResearchFormula researchFormula;
        public int temporaryHealth;
        public int temporaryHealthUntil;
        public int directDamageChange;
        public int directDamageUntil;
        public int terrainResistanceUntil;
        public int echoUntil;
        public int slideTurns;
        public bool waitAttackReady;
        public int charmStacks;
        public int charmExpiryTurn;
        public int itemEffectsRevision;
        public int complaintTapeUses;
        public int counterfeitComplaintTapeUses;
        public List<ActiveGearEffect> gearEffects = new();
        public List<ExpeditionStatus> statuses = new();
        public bool bossDefeated;
        public ulong defeatedKinds;
        public List<int> defeatedEnemyIds = new();
        public bool bossToolTaken;
        public string destroyedBadgeId;
        public string dispatchId;
        [SerializeReference] public ExpeditionLoadout loadout;
        public List<FloorProgress> floors = new();
        public List<ExpeditionEvent> recentEvents = new();

        public int HealthLimit => loadout?.MaxHealth ?? MaximumHealth;
        public int Attack => Mathf.Max(0, (loadout?.Attack ?? 2) +
            ExpeditionStatus.Modifier(statuses, StatusKind.AttackUp, StatusKind.AttackDown));
        public int Defense => loadout?.Defense ?? 0;
        public bool OnFinalFloor => floor == floors.Count - 1;

        public int Roll(int exclusiveMaximum) => DeterministicRoll.Next(ref randomState, exclusiveMaximum);

        internal void RegisterDefeat(EnemyKind kind) => CatalogDiscovery.Add((int)kind, ref defeatedKinds, ref defeatedEnemyIds);

        public bool IsValid(bool allowRebalancedHealth = false)
        {
            if (version != CurrentVersion || configuration is < 0 or > 1 || floors == null ||
                floor < 0 || floor >= floors.Count || turn < 0 || health < 0 ||
                vouchers < 0 || experience < 0 || randomState == 0 || slideTurns < 0 ||
                !Enum.IsDefined(typeof(ExpeditionDifficulty), difficulty) || !Enum.IsDefined(typeof(ExpeditionResult), result) ||
                !Enum.IsDefined(typeof(CargoDistrict), district) || !Enum.IsDefined(typeof(ResearchFormula), researchFormula) ||
                layoutRevision is < 0 or > 2 ||
                mechanismsRevision is < 0 or > 1 || (mechanismsRevision != 0 && layoutRevision == 0) ||
                (district == CargoDistrict.Trial && layoutRevision != 0) || charmStacks is < 0 or > 8 || charmExpiryTurn < 0 ||
                itemEffectsRevision is < 0 or > 1 || complaintTapeUses < 0 || counterfeitComplaintTapeUses < 0 ||
                (health == 0) != (result == ExpeditionResult.Defeated) ||
                (string.IsNullOrEmpty(dispatchId) != (loadout == null)) || (loadout != null && !loadout.IsValid()) ||
                ((!allowRebalancedHealth || loadout == null) && health > HealthLimit))
                return false;
            if (temporaryHealth is < 0 or > 999 || temporaryHealthUntil < 0 || directDamageChange is < -999 or > 999 ||
                directDamageUntil < 0 || terrainResistanceUntil < 0 || echoUntil < 0)
                return false;
            if (!string.IsNullOrEmpty(destroyedBadgeId) && (loadout == null ||
                System.Linq.Enumerable.Any(loadout.AllGear(), gear => gear.id == destroyedBadgeId)))
                return false;
            if (layoutRevision == 2)
            {
                if (generatedLayout == null || generatedLayout.Length != floors.Count ||
                    generatedLayout.Length is < 1 or > DistrictDefinition.MaximumFloors ||
                    Array.Exists(generatedLayout, layout => layout == null || !layout.IsValid()))
                    return false;
            }
            else if (floors.Count != CargoDistricts.Floors || generatedLayout is { Length: > 0 })
                return false;
            if (recentEvents != null && (recentEvents.Count > HistoryLimit || recentEvents.Exists(entry =>
                entry == null || entry.turn < 1 || entry.turn > turn || entry.floor < 0 || entry.floor >= floors.Count || entry.damage < 0 ||
                !float.IsFinite(entry.multiplier) || entry.multiplier < 1f || !entry.item.IsValid() || !entry.phrase.IsValid() ||
                !Enum.IsDefined(typeof(Dandelion.Prototype.RoomCue), entry.cue))))
                return false;
            if ((gearEffects != null && gearEffects.Exists(effect => effect == null || !effect.IsValid())) ||
                !ExpeditionStatus.IsValidList(statuses))
                return false;

            foreach (FloorProgress progress in floors)
            {
                if (progress == null || progress.enemies == null || progress.discoveredRooms < 0 || progress.sightedRooms < 0)
                    return false;
                if (progress.timedTrap is TimedFieldTrap trap && (trap.source != GearKind.OverdueStamp || trap.triggerTurn <= turn))
                    return false;
                if (progress.groundCargo != null && progress.groundCargo.Exists(cargo => cargo == null || !cargo.IsValid()))
                    return false;
                if ((mechanismsRevision == 0 && progress.mechanisms != null) ||
                    (progress.mechanisms != null && !progress.mechanisms.IsValid()))
                    return false;
                foreach (EnemyProgress enemy in progress.enemies)
                {
                    if (enemy == null || !ItemCatalog.IsEnemy(enemy.kind) || enemy.health < 0 || enemy.maxHealth < 0 ||
                        (enemy.maxHealth > 0 && enemy.health > enemy.maxHealth) || enemy.warning == null ||
                        enemy.evasionPenalty is < 0 or > 50 || enemy.investigateUntil < 0 || !ExpeditionStatus.IsValidList(enemy.statuses))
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
        public List<GroundCargo> groundCargo = new();
        public List<Vector2Int> placedTraps = new();
        public List<Vector2Int> Traps => mechanisms?.traps ?? (placedTraps ??= new List<Vector2Int>());
        public int discoveredRooms;
        public int sightedRooms;
        public bool refugeVisited;
        public bool voucherTaken;
        public bool clothTaken;
        public bool specialtyTaken;
        public bool trialTaken;
        public bool tradedSupplies;
        public bool heavyPressUsed;
        public bool enteredBossArea;
        public bool exitRoomRevealed;
        public int falseExitRoom;
        public Vector2Int falseExitCell;
        public bool firstHitProtectionUsed;
        public bool potionCleanseUsed;
        public bool conveyorReversed;
        public List<FrostCell> frost = new();
        [SerializeReference] public TimedFieldTrap timedTrap;
        [SerializeReference] public FloorMechanisms mechanisms;
    }

    [Serializable]
    public sealed class FrostCell
    {
        public Vector2Int cell;
        public int expires;
    }

    [Serializable]
    public sealed class TimedFieldTrap
    {
        public GearKind source;
        public Vector2Int cell;
        public int triggerTurn;
    }

    [Serializable]
    public sealed class GroundCargo
    {
        public Vector2Int cell;
        [SerializeReference] public CargoStack stack;
        public bool wasCarried;
        public bool isFormula;
        public ResearchFormula formula;

        public bool IsValid() => isFormula ? stack == null && Enum.IsDefined(typeof(ResearchFormula), formula) : stack != null && stack.IsValid();
    }

    [Serializable]
    public sealed class FloorMechanisms
    {
        public Vector2Int crate;
        public bool supplyTaken;
        public bool decoyTaken;
        public bool recoveryTaken;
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
        public int maxHealth;
        public int room;
        public bool chasing;
        public Vector2Int lastSeen;
        public Vector2Int noiseSource;
        public int investigateUntil;
        public int specialTarget = -1;
        public int specialPhase;
        public int specialReadyTurn;
        public bool revealed;
        public bool recovering;
        public bool recoveringFromStrike;
        public bool prefersSpecial;
        public bool lootTaken;
        public bool lootRelocated;
        public Vector2Int lootCell;
        public int patrolIndex;
        public int dazedUntilTurn;
        public int evasionPenalty;
        public Vector2Int warningOrigin;
        public Vector2Int warningFocus;
        public List<Vector2Int> warning = new();
        public List<ExpeditionStatus> statuses = new();
        public int HealthLimit => maxHealth > 0 ? maxHealth : ExpeditionBoard.Health(kind);
    }
}
