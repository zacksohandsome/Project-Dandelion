using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum GearEffectTrigger { Equipped, Wait, DirectHit, SwitchFired, TurnEnd }
    public enum GearEffectKind { NextAttack, ChainIncrease, Status }
    public enum ItemEffectTrigger { Use, TrapTriggered }
    public enum ItemEffectKind { HealPlayer, Slide, ReduceEnemyEvasion, DamageTile, Status }
    public enum ItemEffectCondition { Always, PlayerWounded, PlayerBelowHalfHealth }

    [Serializable]
    public sealed class GearEffect
    {
        [HideInInspector] public string id;
        public GearEffectTrigger trigger;
        public ItemEffectCondition condition;
        public GearEffectKind effect;
        [Min(0)] public float strength;
        [Min(0)] public float rarityIncrease;
        [Min(0)] public float rankIncrease;
        [Tooltip("Zero lasts until used by the next attack or until the source gear is unequipped."), Range(0, 99)]
        public int durationTurns;
        public bool refreshOnTrigger = true;
        [Range(1, 8)] public int stackCap = 1;
        public StatusEffect status = new();

        public float Strength(Gear gear) => strength + (int)gear.rarity * rarityIncrease + gear.level * rankIncrease;
    }

    [Serializable]
    public sealed class ItemEffect
    {
        public ItemEffectTrigger trigger;
        public ItemEffectCondition condition;
        public ItemEffectKind effect;
        [Tooltip("HP healed, number of slide moves, evasion points removed, or damage dealt, depending on the effect."), Range(0, 999)]
        public int amount;
        [Tooltip("Duration for reduced evasion. Other effects use Amount."), Range(1, 99)]
        public int durationTurns = 1;
        public StatusEffect status = new();
    }

    [Serializable]
    public sealed class ActiveGearEffect
    {
        public string gearId;
        public string effectId;
        public int stacks;
        public int expiresAtTurn;

        public bool IsActive(int turn) => expiresAtTurn == 0 || turn < expiresAtTurn;
        public bool IsValid() => !string.IsNullOrEmpty(gearId) && !string.IsNullOrEmpty(effectId) &&
            stacks is > 0 and <= 8 && expiresAtTurn >= 0;
    }

    public static class ItemEffectText
    {
        public static string Describe(ItemEffect[] effects)
        {
            var descriptions = new List<string>();
            foreach (ItemEffect effect in effects)
            {
                if (effect == null || (effect.effect != ItemEffectKind.Status && effect.amount <= 0))
                    continue;
                string description = effect.effect switch
                {
                    ItemEffectKind.HealPlayer => GameText.Get("item.effect.heal", "+{0} HP", effect.amount),
                    ItemEffectKind.Slide => GameText.Get("formula.slide", "slides on the next {0} moves", effect.amount),
                    ItemEffectKind.ReduceEnemyEvasion => GameText.Get("item.effect.evasion", "−{0} enemy evasion for {1} turns",
                        Mathf.Clamp(effect.amount, 0, 50), effect.durationTurns),
                    ItemEffectKind.DamageTile => GameText.Get("item.effect.damage", "{0} damage on the target tile", effect.amount),
                    ItemEffectKind.Status => effect.status?.Description ?? "",
                    _ => ""
                };
                if (effect.trigger == ItemEffectTrigger.TrapTriggered)
                    description = GameText.Get("item.effect.trapTrigger", "When triggered: {0}", description);
                descriptions.Add(description + Condition(effect.condition));
            }
            return string.Join(" · ", descriptions);
        }

        public static string Describe(Gear gear)
        {
            var descriptions = new List<string>();
            float direct = gear.Mitigation(false);
            float hazard = gear.Mitigation(true);
            if (gear.Slot == GearSlot.Armor || direct > 0 || hazard > 0)
                descriptions.Add(GameText.Get("gear.mitigation", "Direct protection {0:P0} / floor hazards {1:P0}", direct, hazard));
            descriptions.AddRange(DescribeTriggeredEffects(gear));
            return string.Join("\n", descriptions);
        }

        private static IEnumerable<string> DescribeTriggeredEffects(Gear gear)
        {
            foreach (GearEffect effect in ItemCatalog.Current.Effects(gear.kind))
            {
                if (effect == null)
                    continue;
                string trigger = effect.trigger switch
                {
                    GearEffectTrigger.Equipped => GameText.Get("gear.trigger.equipped", "When equipped"),
                    GearEffectTrigger.Wait => GameText.Get("gear.trigger.wait", "After waiting"),
                    GearEffectTrigger.DirectHit => GameText.Get("gear.trigger.hit", "On direct hit"),
                    GearEffectTrigger.TurnEnd => GameText.Get("status.triggerEnd", "After each action opportunity"),
                    _ => GameText.Get("gear.trigger.switch", "When a switch fires")
                };
                if (effect.effect == GearEffectKind.Status)
                {
                    if (effect.status != null)
                        yield return GameText.Get("gear.effect.line", "{0}: {1}{2}", trigger, effect.status.Description, Condition(effect.condition));
                    continue;
                }
                string detail = effect.effect == GearEffectKind.NextAttack
                    ? GameText.Get("gear.effect.nextAttack", "+{0} damage on the next attack", Mathf.RoundToInt(effect.Strength(gear)))
                    : GameText.Get("gear.effect.chain", "+{0:P0} chain damage", effect.Strength(gear));
                if (effect.durationTurns > 0)
                    detail += GameText.Get("gear.effect.duration", " · {0} turns", effect.durationTurns);
                if (effect.stackCap > 1)
                    detail += GameText.Get("gear.effect.stacks", " · up to {0} stacks", effect.stackCap);
                yield return GameText.Get("gear.effect.line", "{0}: {1}{2}", trigger, detail, Condition(effect.condition));
            }
        }

        private static string Condition(ItemEffectCondition condition) => condition switch
        {
            ItemEffectCondition.PlayerWounded => GameText.Get("item.condition.wounded", " (while wounded)"),
            ItemEffectCondition.PlayerBelowHalfHealth => GameText.Get("item.condition.half", " (at half HP or lower)"),
            _ => ""
        };
    }
}
