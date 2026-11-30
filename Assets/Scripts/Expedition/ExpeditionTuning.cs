using System;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum EnemyBehavior { Strike, Pursue, Patrol, Wait }
    public enum CharmTrigger { Equipped, Wait, DirectHit, SwitchFired }
    public enum CharmEffect { NextAttack, ChainIncrease }

    [CreateAssetMenu(menuName = "Dandelion/Expedition Tuning")]
    public sealed class ExpeditionTuning : ScriptableObject
    {
        [Range(0, 50)] public int playerEvasion;
        [Range(0, 50)] public int powderReduction = 40;
        [Range(1, 12)] public int powderTurns = 3;
        public EnemyTuning[] enemies =
        {
            new() { kind = EnemyKind.Chicken },
            new() { kind = EnemyKind.PalletTug },
            new() { kind = EnemyKind.Shawarma, evasion = 40 },
            new() { kind = EnemyKind.GiantShawarma },
            new() { kind = EnemyKind.TestRobot }
        };
        public CharmTuning[] charms =
        {
            new() { kind = GearKind.CrewBadge, trigger = CharmTrigger.Wait, effect = CharmEffect.NextAttack, strength = 1f, rarityIncrease = 1f },
            new() { kind = GearKind.LinkCharm, trigger = CharmTrigger.Equipped, effect = CharmEffect.ChainIncrease, strength = .25f, rarityIncrease = .1f }
        };

        public EnemyTuning ForEnemy(EnemyKind kind) => Array.Find(enemies, entry => entry != null && entry.kind == kind);
        public CharmTuning ForCharm(GearKind kind) => Array.Find(charms, entry => entry != null && entry.kind == kind);
    }

    [Serializable]
    public sealed class EnemyTuning
    {
        public EnemyKind kind;
        [Min(0)] public int defense;
        [Range(0, 50)] public int evasion;
        public EnemyBehavior[] behaviorOrder = { EnemyBehavior.Strike, EnemyBehavior.Pursue, EnemyBehavior.Patrol };
    }

    [Serializable]
    public sealed class CharmTuning
    {
        public GearKind kind;
        public CharmTrigger trigger;
        public CharmEffect effect;
        [Min(0)] public float strength;
        [Min(0)] public float rarityIncrease;
        [Tooltip("Zero keeps the effect until consumed by an attack or unequipped."), Min(0)] public int durationTurns;
        public bool refreshOnTrigger = true;
        [Range(1, 8)] public int stackCap = 1;
    }
}
