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
            StatusOperation.Apply => DescribeApplication(),
            StatusOperation.Remove => GameText.Get("status.effectRemove", "Remove {0}", ExpeditionStatus.NameOf(kind)),
            StatusOperation.ClearDebuffs => GameText.Get("status.effectDebuffs", "Clear debuffs"),
            StatusOperation.ClearBuffs => GameText.Get("status.effectBuffs", "Clear buffs"),
            _ => GameText.Get("status.effectClear", "Clear all current statuses")
        };

        // 從結算用的資料組裝品項說明。施加機率和每次行動的發作機率分開顯示。
        private string DescribeApplication()
        {
            int duration = Mathf.Clamp(turns, 1, 99);
            int magnitude = Mathf.Clamp(strength, 1, 100);
            string outcome;
            if (kind == StatusKind.Paralysis && magnitude == 100)
            {
                outcome = duration == 1
                    ? GameText.Get("status.applySkipNext", "Paralysis makes the target skip its next action")
                    : GameText.Get("status.applySkipActions", "Paralysis makes the target skip its next {0} actions", duration);
            }
            else
            {
                string effect = kind switch
                {
                    StatusKind.Paralysis => GameText.Get("status.applyParalysis",
                        "Paralysis gives a {0}% chance to skip each action", magnitude),
                    StatusKind.Confusion => GameText.Get("status.applyConfusion",
                        "Confusion gives a {0}% chance to change each action", magnitude),
                    StatusKind.Poison => GameText.Get("status.applyPoison",
                        "Poison deals {0} HP damage after each action opportunity", magnitude),
                    StatusKind.Regeneration => GameText.Get("status.applyRegeneration",
                        "Recover {0} HP after each action opportunity", magnitude),
                    StatusKind.AttackUp or StatusKind.AttackDown => GameText.Get("status.applyAttack",
                        "Attack power {0:+0;-0}", kind == StatusKind.AttackUp ? magnitude : -magnitude),
                    StatusKind.EvasionUp or StatusKind.EvasionDown => GameText.Get("status.applyEvasion",
                        "Evasion {0:+0;-0} percentage points", kind == StatusKind.EvasionUp ? magnitude : -magnitude),
                    _ => ExpeditionStatus.NameOf(kind)
                };
                outcome = duration == 1
                    ? GameText.Get("status.applyOneTurn", "{0} · 1 turn", effect)
                    : GameText.Get("status.applyTurns", "{0} · {1} turns", effect, duration);
            }

            return chance < 100
                ? GameText.Get("status.applyChance", "{0}% chance to apply · {1}", Mathf.Max(0, chance), outcome)
                : outcome;
        }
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
