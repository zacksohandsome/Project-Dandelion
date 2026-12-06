using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum GearEffectTrigger { Equipped, Wait, DirectHit, SwitchFired, TurnEnd, EscapedWarning }
    public enum GearEffectKind { NextAttack, ChainIncrease, Status }
    public enum ItemEffectTrigger { Use, TrapTriggered }
    public enum ItemEffectKind
    {
        HealPlayer, Slide, ReduceEnemyEvasion, DamageTile, Status, HealOverTime, DirectDamage, InvestigateNoise, RevealExit,
        TemporaryHealth, DirectDamageChange, TerrainResistance, EchoLocation, RecallInvestigators, RevealFalseExit
    }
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

        public bool HasEffect => effect is ItemEffectKind.Status or ItemEffectKind.RevealExit or
            ItemEffectKind.RecallInvestigators or ItemEffectKind.RevealFalseExit or
            ItemEffectKind.TerrainResistance or ItemEffectKind.EchoLocation ||
            (effect == ItemEffectKind.DirectDamageChange ? amount != 0 : amount > 0);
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
                if (effect == null || !effect.HasEffect)
                    continue;
                string description = effect.effect switch
                {
                    ItemEffectKind.HealPlayer => GameText.Get("item.effect.heal", "+{0} HP", effect.amount),
                    ItemEffectKind.Slide => GameText.Get("formula.slide", "slides on the next {0} moves", effect.amount),
                    ItemEffectKind.ReduceEnemyEvasion => GameText.Get("item.effect.evasion", "−{0} enemy evasion for {1} turns",
                        Mathf.Clamp(effect.amount, 0, 50), effect.durationTurns),
                    ItemEffectKind.DamageTile => GameText.Get("item.effect.damage", "{0} damage on the target tile", effect.amount),
                    ItemEffectKind.Status => effect.status?.Description ?? "",
                    ItemEffectKind.HealOverTime => GameText.Get("item.effect.healOverTime", "+{0} HP for the next {1} turns", effect.amount, effect.durationTurns),
                    ItemEffectKind.DirectDamage => GameText.Get("item.effect.directDamage", "{0} direct damage", effect.amount),
                    ItemEffectKind.InvestigateNoise => GameText.Get("item.effect.investigate", "Patrolling enemies investigate for up to {0} turns", effect.amount),
                    ItemEffectKind.RevealExit => GameText.Get("item.effect.revealExit", "Mark the exit room on the floor map"),
                    ItemEffectKind.RecallInvestigators => GameText.Get("item.effect.recallInvestigators", "Enemies investigating a sound return to patrol if they have not detected you"),
                    ItemEffectKind.RevealFalseExit => GameText.Get("item.effect.revealFalseExit", "Mark a reachable room as the exit. The marker disappears when you enter the room"),
                    ItemEffectKind.TemporaryHealth => GameText.Get("item.effect.temporaryHealth", "+{0} temporary HP for {1} turns", effect.amount, effect.durationTurns),
                    ItemEffectKind.DirectDamageChange => GameText.Get("item.effect.directDamageChange", "{0:+0;-0} outgoing and incoming direct damage for {1} turns", effect.amount, effect.durationTurns),
                    ItemEffectKind.TerrainResistance => GameText.Get("item.effect.terrainResistance", "Resist ice and conveyor movement for {0} turns", effect.durationTurns),
                    ItemEffectKind.EchoLocation => GameText.Get("item.effect.echoLocation", "Mark nearby enemies for {0} turns and emit a sound", effect.durationTurns),
                    _ => ""
                };
                if (effect.trigger == ItemEffectTrigger.TrapTriggered)
                    description = GameText.Get("item.effect.trapTrigger", "When triggered: {0}", description);
                else if (effect.effect == ItemEffectKind.Status &&
                    effect.status is { operation: StatusOperation.Apply, target: StatusTarget.Target })
                    description = GameText.Get("item.effect.targetHit", "On hit · {0}", description);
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
            ItemCatalog.GearBalance balance = ItemCatalog.Current.Balance(gear.kind);
            if (balance.firstHitProtection > 0)
                descriptions.Add(GameText.Get("gear.firstHitProtection", "First direct hit each floor: {0:P0} protection", balance.firstHitProtection));
            if (balance.waitProtection > 0)
                descriptions.Add(GameText.Get("gear.waitProtection", "Waiting grants {0:P0} direct protection this turn", balance.waitProtection));
            if (balance.waitDetectionReduction > 0)
                descriptions.Add(GameText.Get("gear.waitDetection", "While waiting, enemies that are not pursuing must be {0} tiles closer to spot you", balance.waitDetectionReduction));
            if (balance.poisonResistance > 0)
                descriptions.Add(GameText.Get("gear.poisonResistance", "Poison resistance {0}%", balance.poisonResistance));
            if (balance.extraVouchers > 0)
                descriptions.Add(GameText.Get("gear.extraVouchers", "+{0} vouchers on pickup each floor", balance.extraVouchers));
            if (balance.cleanseWithPotion)
                descriptions.Add(GameText.Get("gear.cleanseWithPotion", "Once per floor, a recovery potion also clears your debuffs"));
            if (balance.interceptLethalHit)
                descriptions.Add(GameText.Get("gear.interceptLethalHit", "Once per expedition, breaks to survive a lethal direct hit at 1 HP"));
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
                    GearEffectTrigger.EscapedWarning => GameText.Get("gear.trigger.escapedWarning", "After stepping out of a warning"),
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
