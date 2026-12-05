using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum StatusKind { Poison, Confusion, Paralysis, AttackUp, AttackDown, EvasionUp, EvasionDown, Regeneration }
    public enum StatusOperation { Apply, Remove, ClearDebuffs, ClearBuffs, ClearAll }
    public enum StatusTarget { Self, Target }

    [Serializable]
    public sealed class StatusEffect
    {
        public StatusOperation operation;
        public StatusTarget target;
        public StatusKind kind;
        [Tooltip("Damage for poison, trigger percent for confusion/paralysis, or stat points for a modifier.")]
        [Range(1, 100)] public int strength = 1;
        [Range(0, 100)] public int chance = 100;
        [Range(1, 99)] public int turns = 1;

        public string Description => operation switch
        {
            StatusOperation.Apply => GameText.Get("status.effectApply", "Apply {0} ({1}) for {2} turns · {3}% chance",
                ExpeditionStatus.NameOf(kind), strength, turns, chance),
            StatusOperation.Remove => GameText.Get("status.effectRemove", "Remove {0}", ExpeditionStatus.NameOf(kind)),
            StatusOperation.ClearDebuffs => GameText.Get("status.effectDebuffs", "Clear debuffs"),
            StatusOperation.ClearBuffs => GameText.Get("status.effectBuffs", "Clear buffs"),
            _ => GameText.Get("status.effectClear", "Clear all current statuses")
        };
    }

    [Serializable]
    public sealed class StatusResistance
    {
        public StatusKind kind;
        [Range(0, 100)] public int percent;
        public bool immune;

        public bool HasEffect => immune || percent > 0;

        public string Description => immune
            ? GameText.Get("status.detailImmune", "{0} · immune", ExpeditionStatus.NameOf(kind))
            : GameText.Get("status.detailResistance", "{0} · {1}% resistance", ExpeditionStatus.NameOf(kind), percent);
    }

    [Serializable]
    public sealed class ExpeditionStatus
    {
        public StatusKind kind;
        public int strength;
        public int remaining;

        public static string NameOf(StatusKind kind)
        {
            if (kind == StatusKind.Regeneration)
                return GameText.Get("status.regenerationName", "Regeneration");
            return GameText.Ui(kind switch
            {
                StatusKind.Poison => "Poison",
                StatusKind.Confusion => "Confusion",
                StatusKind.Paralysis => "Paralysis",
                StatusKind.AttackUp => "Attack up",
                StatusKind.AttackDown => "Attack down",
                StatusKind.EvasionUp => "Evasion up",
                StatusKind.EvasionDown => "Evasion down",
                _ => kind.ToString()
            });
        }

        public static bool IsBuff(StatusKind kind) => kind is StatusKind.AttackUp or StatusKind.EvasionUp or StatusKind.Regeneration;

        internal static bool IsValidList(List<ExpeditionStatus> statuses)
        {
            if (statuses == null)
                return true;
            var kinds = new HashSet<StatusKind>();
            return statuses.TrueForAll(entry => entry != null && Enum.IsDefined(typeof(StatusKind), entry.kind) &&
                entry.strength is >= 1 and <= 100 && entry.remaining is >= 1 and <= 99 && kinds.Add(entry.kind));
        }

        internal static int Strength(List<ExpeditionStatus> statuses, StatusKind kind) =>
            statuses?.Find(entry => entry.kind == kind)?.strength ?? 0;

        internal static int Modifier(List<ExpeditionStatus> statuses, StatusKind up, StatusKind down) =>
            Strength(statuses, up) - Strength(statuses, down);

        internal static void Merge(List<ExpeditionStatus> statuses, StatusKind kind, int strength, int turns)
        {
            int index = statuses.FindIndex(entry => entry.kind == kind);
            var refreshed = new ExpeditionStatus
            {
                kind = kind,
                strength = Mathf.Clamp(strength, 1, 100),
                remaining = Mathf.Clamp(turns, 1, 99)
            };
            if (index < 0)
            {
                statuses.Add(refreshed);
                return;
            }
            refreshed.strength = Mathf.Max(refreshed.strength, statuses[index].strength);
            if (refreshed.remaining < statuses[index].remaining)
            {
                statuses[index].strength = refreshed.strength;
                return;
            }
            statuses[index] = refreshed;
        }
    }
}
