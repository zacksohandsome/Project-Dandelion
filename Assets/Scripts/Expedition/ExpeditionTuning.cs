using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum EnemyBehavior { Strike, Pursue, Patrol, Wait }

    [CreateAssetMenu(menuName = "Dandelion/Expedition Tuning")]
    public sealed class ExpeditionTuning : ScriptableObject
    {
        public ExpeditionFieldBalance field = new();
        [Range(0, 50)] public int playerEvasion;
        public EnemyTuning[] enemies =
        {
            new() { kind = EnemyKind.Chicken },
            new() { kind = EnemyKind.PalletTug },
            new() { kind = EnemyKind.Shawarma, evasion = 40 },
            new() { kind = EnemyKind.GiantShawarma },
            new() { kind = EnemyKind.TestRobot }
        };
        public EnemyTuning ForEnemy(EnemyKind kind) => Array.Find(enemies, entry => entry != null && entry.kind == kind);

        public IEnumerable<EnemyKind> Kinds => ((EnemyKind[])Enum.GetValues(typeof(EnemyKind)))
            .Concat(enemies.Where(entry => entry != null).Select(entry => entry.kind)).Distinct();

#if UNITY_EDITOR
        public void AddEnemyDefinition(int id) => enemies = enemies.Append(new EnemyTuning
        {
            kind = (EnemyKind)id,
            health = 6,
            strikeDamage = 1
        }).ToArray();
#endif

        public int StrikeDamage(EnemyKind kind) => ForEnemy(kind)?.strikeDamage is int damage && damage > 0
            ? damage : kind == EnemyKind.TestRobot ? 3 : 1;

        public int BaseEnemyHealth(EnemyKind kind) => ForEnemy(kind)?.health is int health && health > 0
            ? health : ExpeditionBoard.Health(kind);

        public int BaseEnemyDefense(EnemyKind kind) => Mathf.Max(0, ForEnemy(kind)?.defense ?? 0);

        public int BaseEnemyEvasion(EnemyKind kind) => Mathf.Clamp(ForEnemy(kind)?.evasion ?? DefaultEnemyEvasion(kind), 0, 50);

        public static int DefaultEnemyEvasion(EnemyKind kind) => kind == EnemyKind.Shawarma ? 40 : 0;
    }

    [Serializable]
    public sealed class ExpeditionFieldBalance
    {
        [Min(1)] public int vouchersPerPickup = 6;
        [Min(0)] public int supplyVoucherCost = 4;
        [Min(1)] public int supplyRecovery = 3;
        public RegionalSupply[] regionalSupplies = Array.Empty<RegionalSupply>();
        [Min(1)] public int floorHazardDamage = 4;
        [Min(1)] public int heavyPressDamage = 3;
        [Min(1)] public int heavyPressRange = 3;
        [Min(1)] public int dropPlateDamage = 3;
        public Sprite sidePressOpen;
        public Sprite sidePressClosed;
        [Min(1)] public int freezerBreathDamage = 4;
        [Min(1)] public int sortingPulseDamage = 3;
        [Min(1)] public int palletChargeDamage = 3;
        [Min(1)] public int shawarmaChargeDamage = 4;
        [Min(1)] public int cabinetBaitDamage = 6;
        [Min(1)] public int parcelStrikeDamage = 2;
        [Min(0)] public float chainIncreasePerLink = .25f;
        [Min(1)] public float chainMultiplierCap = 2f;
    }

    [Serializable]
    public struct RegionalSupply
    {
        public CargoDistrict district;
        public CargoKind item;
        [Min(1)] public int quantity;
        [Min(0)] public int voucherCost;
    }

    [Serializable]
    public sealed class EnemyTuning
    {
        public EnemyKind kind;
        [Tooltip("Zero uses the original enemy health. This value applies to newly generated floors.")]
        [Min(0)] public int health;
        [Min(0)] public int defense;
        [Tooltip("Strike damage. Zero keeps the original attack damage for built-in enemies.")]
        [Min(0)] public int strikeDamage;
        [Range(0, 50)] public int evasion;
        public EnemyBehavior[] behaviorOrder = { EnemyBehavior.Strike, EnemyBehavior.Pursue, EnemyBehavior.Patrol };
        public StatusResistance[] resistances = Array.Empty<StatusResistance>();
        public Sprite idleSprite;
        [Tooltip("Optional sprite for a left-facing warning. It is mirrored for the right-facing warning.")]
        public Sprite warnLeft;
        [Tooltip("Optional sprite for a left-facing action. It is mirrored for the right-facing action.")]
        public Sprite actLeft;
        public Sprite attackSprite;
        public AudioClip attackSound;
    }

}
