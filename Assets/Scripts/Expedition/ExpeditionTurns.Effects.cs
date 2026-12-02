using System;
using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionTurns
    {
        public bool HasActiveGearEffect => State.gearEffects.Exists(effect => effect.IsActive(State.turn));

        private IEnumerable<Gear> EquippedGear() => State.loadout?.EquippedGear() ?? Enumerable.Empty<Gear>();

        private bool MeetsCondition(ItemEffectCondition condition) => condition switch
        {
            ItemEffectCondition.PlayerWounded => State.health < State.HealthLimit,
            ItemEffectCondition.PlayerBelowHalfHealth => State.health <= State.HealthLimit / 2,
            _ => true
        };

        private void EquipNewGear(HashSet<string> previouslyEquipped)
        {
            var equipped = new HashSet<string>(EquippedGear().Select(gear => gear.id));
            State.gearEffects.RemoveAll(active => !equipped.Contains(active.gearId));
            TriggerGearEffects(GearEffectTrigger.Equipped, previouslyEquipped);
        }

        private void TriggerGearEffects(GearEffectTrigger trigger, HashSet<string> excludedGear = null, Vector2Int? target = null)
        {
            foreach (Gear gear in EquippedGear())
            {
                if (excludedGear != null && excludedGear.Contains(gear.id))
                    continue;
                foreach (GearEffect effect in ItemCatalog.Current.Effects(gear.kind))
                {
                    if (effect == null || string.IsNullOrEmpty(effect.id) || effect.trigger != trigger || !MeetsCondition(effect.condition))
                        continue;
                    if (effect.effect == GearEffectKind.Status)
                    {
                        ApplyStatus(effect.status, target);
                        continue;
                    }
                    ActiveGearEffect active = State.gearEffects.Find(entry => entry.gearId == gear.id && entry.effectId == effect.id);
                    if (active == null)
                    {
                        active = new ActiveGearEffect { gearId = gear.id, effectId = effect.id };
                        State.gearEffects.Add(active);
                    }
                    bool started = active.stacks == 0 || !active.IsActive(State.turn);
                    active.stacks = started ? 1 : Mathf.Min(active.stacks + 1, Mathf.Clamp(effect.stackCap, 1, 8));
                    if (started || effect.refreshOnTrigger)
                        active.expiresAtTurn = effect.durationTurns > 0 ? State.turn + effect.durationTurns + 1 : 0;
                }
            }
        }

        private float GearEffectStrength(GearEffectKind kind, bool consume = false)
        {
            float total = 0f;
            foreach (Gear gear in EquippedGear())
            {
                foreach (GearEffect effect in ItemCatalog.Current.Effects(gear.kind))
                {
                    if (effect == null || effect.effect != kind)
                        continue;
                    ActiveGearEffect active = State.gearEffects.Find(entry => entry.gearId == gear.id && entry.effectId == effect.id);
                    if (active == null || !active.IsActive(State.turn))
                        continue;
                    total += effect.Strength(gear) * active.stacks;
                    if (consume)
                        State.gearEffects.Remove(active);
                }
            }
            return total;
        }

        private int ConsumeAttackBonus() => Mathf.RoundToInt(GearEffectStrength(GearEffectKind.NextAttack, consume: true));

        private bool DrinkRecoveryPotion(CargoKind kind)
        {
            if (State.loadout == null || !State.loadout.SpendMaterial(kind))
                return false;
            bool counterfeit = kind == CargoKind.CounterfeitRecoveryPotion;
            var change = new ExpeditionItemChange(kind, -1);
            Emit(RoomCue.Recover, State.player, "", item: change);
            ApplyItemEffects(ItemCatalog.Current.Effects(kind), ItemEffectTrigger.Use, State.player, "Counterfeit recovery potion");
            Message = counterfeit ? "The recovery potion was counterfeit." : change.Description;
            if (counterfeit)
                Emit(RoomCue.PickUp, State.player, Message, silent: true);
            return true;
        }

        private void ApplyItemEffects(ItemEffect[] effects, ItemEffectTrigger trigger, Vector2Int target, string source, int depth = 0)
        {
            foreach (ItemEffect effect in effects)
            {
                if (effect == null || effect.trigger != trigger || !MeetsCondition(effect.condition) ||
                    (effect.effect != ItemEffectKind.Status && effect.amount <= 0))
                    continue;
                switch (effect.effect)
                {
                    case ItemEffectKind.HealPlayer when State.health > 0:
                        Recover(effect.amount);
                        break;
                    case ItemEffectKind.Slide when State.health > 0:
                        State.slideTurns = Mathf.Max(State.slideTurns, effect.amount);
                        break;
                    case ItemEffectKind.ReduceEnemyEvasion:
                        ReduceEvasion(EnemyAt(target), effect.amount, effect.durationTurns);
                        break;
                    case ItemEffectKind.DamageTile:
                        DamageAt(target, effect.amount, depth, source);
                        break;
                    case ItemEffectKind.Status:
                        ApplyStatus(effect.status, target);
                        break;
                }
            }
        }

        private void ReduceEvasion(EnemyProgress enemy, int amount, int turns)
        {
            if (enemy == null)
                return;
            ApplyStatus(new StatusEffect
            {
                target = StatusTarget.Target,
                kind = StatusKind.EvasionDown,
                strength = Mathf.Clamp(amount, 1, 50),
                turns = turns
            }, enemy.position);
        }

        private void RestoreItemEffects()
        {
            State.gearEffects ??= new List<ActiveGearEffect>();
            var equipped = EquippedGear().ToDictionary(gear => gear.id);
            State.gearEffects.RemoveAll(active => !active.IsActive(State.turn) ||
                !equipped.TryGetValue(active.gearId, out Gear gear) ||
                !Array.Exists(ItemCatalog.Current.Effects(gear.kind), effect => effect?.id == active.effectId));

            if (State.itemEffectsRevision != 0)
                return;
            if (State.loadout?.charm is Gear charm)
                RestoreLegacyCharm(charm);
            State.itemEffectsRevision = 1;
            State.waitAttackReady = false;
            State.charmStacks = 0;
            State.charmExpiryTurn = 0;

            int powderPenalty = ItemCatalog.Current.Effects(CargoKind.DullingPowder).FirstOrDefault(effect =>
                effect != null && effect.trigger == ItemEffectTrigger.Use && effect.effect == ItemEffectKind.ReduceEnemyEvasion)?.amount ?? 0;
            foreach (FloorProgress floor in State.floors)
                foreach (EnemyProgress enemy in floor.enemies)
                    if (enemy.dazedUntilTurn > State.turn && enemy.evasionPenalty == 0)
                        enemy.evasionPenalty = Mathf.Clamp(powderPenalty, 0, 50);
        }

        private void RestoreLegacyCharm(Gear charm)
        {
            GearEffect[] definitions = ItemCatalog.Current.Effects(charm.kind);
            GearEffectKind kind = charm.kind == GearKind.LinkCharm ? GearEffectKind.ChainIncrease : GearEffectKind.NextAttack;
            GearEffect legacy = Array.Find(definitions, effect => effect != null && effect.effect == kind);
            if (legacy == null || State.gearEffects.Exists(active => active.gearId == charm.id && active.effectId == legacy.id))
                return;
            if (State.charmStacks > 0 && (State.charmExpiryTurn == 0 || State.charmExpiryTurn > State.turn))
                State.gearEffects.Add(new ActiveGearEffect
                {
                    gearId = charm.id,
                    effectId = legacy.id,
                    stacks = State.charmStacks,
                    expiresAtTurn = State.charmExpiryTurn
                });
            else if ((State.waitAttackReady && kind == GearEffectKind.NextAttack) ||
                (State.mechanismsRevision == 0 && kind == GearEffectKind.ChainIncrease))
                State.gearEffects.Add(new ActiveGearEffect { gearId = charm.id, effectId = legacy.id, stacks = 1 });
        }
    }
}
