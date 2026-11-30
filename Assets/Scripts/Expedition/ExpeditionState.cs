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
        public const int CurrentVersion = 2;
        public const int MaximumHealth = 10;

        public int version = CurrentVersion;
        public int seed;
        public int randomState;
        public ExpeditionDifficulty difficulty;
        public ExpeditionResult result;
        public int configuration;
        public int floor;
        public int turn;
        public Vector2Int player;
        public int health = MaximumHealth;
        public int vouchers;
        public int experience;
        public bool hasTrialDrink;
        public int slideTurns;
        public bool bossDefeated;
        public bool bossToolTaken;
        public List<FloorProgress> floors = new();

        public int Roll(int exclusiveMaximum)
        {
            // The random state belongs to this expedition and is saved after every complete turn.
            unchecked
            {
                uint next = (uint)randomState;
                next ^= next << 13;
                next ^= next >> 17;
                next ^= next << 5;
                randomState = (int)next;
                return (int)(next % (uint)exclusiveMaximum);
            }
        }

        public bool IsValid()
        {
            if (version != CurrentVersion || configuration is < 0 or > 1 || floor is < 0 or > 1 ||
                floors == null || floors.Count != 2 || turn < 0 || health is < 0 or > MaximumHealth ||
                vouchers < 0 || experience < 0 || randomState == 0 || slideTurns < 0 ||
                !Enum.IsDefined(typeof(ExpeditionDifficulty), difficulty) || !Enum.IsDefined(typeof(ExpeditionResult), result) ||
                (health == 0) != (result == ExpeditionResult.Defeated))
                return false;

            foreach (FloorProgress progress in floors)
            {
                if (progress == null || progress.enemies == null || progress.discoveredRooms < 0)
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
        public bool voucherTaken;
        public bool trialTaken;
        public bool heavyPressUsed;
        public bool enteredBossArea;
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
        public Vector2Int warningOrigin;
        public List<Vector2Int> warning = new();
    }
}
