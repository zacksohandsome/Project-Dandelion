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
        public bool PotionCleanseReady => !Current.potionCleanseUsed && CharmBalance?.cleanseWithPotion == true;
        public bool BadgeReady => string.IsNullOrEmpty(State.destroyedBadgeId) && CharmBalance?.interceptLethalHit == true;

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
        internal int DisplayAttack => Mathf.Max(0, State.Attack + Mathf.RoundToInt(GearEffectStrength(GearEffectKind.NextAttack)) + DirectDamageModifier);

        // 從目前存檔狀態計算可見效果，HUD 與詳情共用相同的期限。
        internal IEnumerable<StatusPresentation> TemporaryStatuses()
        {
            if (State.slideTurns > 0)
                yield return new(StatusIcon.Slide, GameText.Get("status.slideName", "Sliding"),
                    GameText.Get("status.slideEffect", "Move an extra tile when possible. Each movement consumes one use."),
                    uses: State.slideTurns, negative: true);
            if (State.temporaryHealth > 0)
                yield return new(StatusIcon.TemporaryHealth, GameText.Get("status.temporaryHealthName", "Temporary HP"),
                    GameText.Get("status.temporaryHealthEffect", "Absorbs up to {0} damage before normal HP is lost.", State.temporaryHealth),
                    Mathf.Max(1, State.temporaryHealthUntil - State.turn + 1));
            if (DirectDamageModifier != 0)
                yield return new(DirectDamageModifier > 0 ? StatusIcon.DirectDamageUp : StatusIcon.DirectDamageDown,
                    DirectDamageModifier > 0 ? GameText.Get("status.damageUpName", "Direct damage up") :
                        GameText.Get("status.damageDownName", "Direct damage down"),
                    GameText.Get("status.directDamageEffect", "{0:+0;-0} outgoing and incoming direct damage.", DirectDamageModifier),
                    State.directDamageUntil - State.turn + 1, negative: DirectDamageModifier < 0);
            if (ResistsTerrain)
                yield return new(StatusIcon.TerrainResistance, GameText.Get("status.resistanceName", "Terrain resistance"),
                    GameText.Get("status.resistanceEffect", "Ignores ice and conveyor movement."), State.terrainResistanceUntil - State.turn + 1);
            if (EchoActive)
                yield return new(StatusIcon.Echo, GameText.Get("status.echoName", "Echo detection"),
                    GameText.Get("status.echoEffect", "Reveals enemies on this floor."), State.echoUntil - State.turn + 1);
            if (PotionCleanseReady)
                yield return new(StatusIcon.PotionCleanse, GameText.Get("gear.potionReady", "Potion cleanse ready"),
                    GameText.Get("status.cleanseEffect", "A recovery potion removes active debuffs. Restored on the next floor."), uses: 1);
            if (BadgeReady)
                yield return new(StatusIcon.BadgeReady, GameText.Get("gear.badgeReady", "Substitute badge ready"),
                    GameText.Get("status.badgeEffect", "Intercepts lethal damage once and consumes the badge."), uses: 1);
            foreach (Gear equipped in EquippedGear())
                foreach (GearEffect effect in ItemCatalog.Current.Effects(equipped.kind))
                {
                    if (effect == null || effect.effect is not (GearEffectKind.NextAttack or GearEffectKind.ChainIncrease))
                        continue;
                    ActiveGearEffect active = State.gearEffects.Find(entry => entry.gearId == equipped.id &&
                        entry.effectId == effect.id && entry.IsActive(State.turn));
                    if (active == null)
                        continue;
                    int remaining = active.expiresAtTurn == 0 ? 0 : active.expiresAtTurn - State.turn;
                    float value = effect.Strength(equipped) * active.stacks;
                    bool attack = effect.effect == GearEffectKind.NextAttack;
                    yield return attack
                        ? new(StatusIcon.NextAttack, GameText.Get("status.nextAttackName", "Next attack bonus"),
                            GameText.Get("status.nextAttackEffect", "{0:+0;-0} damage on the next strike. Unequipping removes the bonus.", value),
                            remaining, uses: 1)
                        : new(StatusIcon.ChainIncrease, GameText.Get("status.chainName", "Chain bonus"),
                            GameText.Get("status.chainEffect", "{0:+0.##;-0.##} chain multiplier while equipped.", value), remaining);
                }
        }

        private bool DrinkRecoveryPotion(CargoKind kind)
        {
            if (State.loadout == null || !State.loadout.SpendMaterial(kind))
                return false;
            bool counterfeit = kind == CargoKind.CounterfeitRecoveryPotion;
            var change = new ExpeditionItemChange(kind, -1);
            ExpeditionEvent drink = Emit(RoomCue.Recover, State.player, "", item: change);
            int before = State.health;
            ApplyItemEffects(ItemCatalog.Current.Effects(kind), ItemEffectTrigger.Use, State.player, "Counterfeit recovery potion");
            var recovery = counterfeit ? default : new JournalPhrase(JournalPhraseKind.HealthRecovered,
                amount: Mathf.Max(0, State.health - before));
            drink.phrase = recovery;
            if (!counterfeit)
                drink.playerHealth = State.health;
            if (!counterfeit)
                TryCleanseWithPotion();
            Message = counterfeit ? "The recovery potion was counterfeit." : recovery.Present("");
            if (counterfeit)
                Emit(RoomCue.PickUp, State.player, Message, silent: true);
            return true;
        }

        private void TryCleanseWithPotion()
        {
            if (!PotionCleanseReady)
                return;
            if (Statuses(null).RemoveAll(status => !ExpeditionStatus.IsBuff(status.kind)) == 0)
                return;
            Current.potionCleanseUsed = true;
            StatusCue(null, GameText.Get("gear.potionCleansed", "Recovery potion cleared debuffs."));
        }

        private ItemCatalog.GearBalance ArmorBalance => State.loadout?.armor is Gear armor
            ? ItemCatalog.Current.Balance(armor.kind) : null;

        private ItemCatalog.GearBalance CharmBalance => State.loadout?.charm is Gear charm
            ? ItemCatalog.Current.Balance(charm.kind) : null;

        private float PlayerProtection(bool environment)
        {
            float protection = State.loadout?.Mitigation(environment) ?? 0f;
            if (environment || ArmorBalance is not ItemCatalog.GearBalance armor)
                return protection;
            if (waitedThisTurn)
                protection += armor.waitProtection;
            if (!Current.firstHitProtectionUsed && armor.firstHitProtection > 0)
            {
                Current.firstHitProtectionUsed = true;
                protection += armor.firstHitProtection;
                StatusCue(null, GameText.Get("gear.armorBroke", "The outer bubble layer absorbed the hit."));
            }
            return Mathf.Clamp01(protection);
        }

        private int InterceptLethalHit(int damage)
        {
            if (State.health <= 0 || damage < State.health || !string.IsNullOrEmpty(State.destroyedBadgeId) ||
                CharmBalance?.interceptLethalHit != true)
                return damage;
            Gear badge = State.loadout.charm;
            State.destroyedBadgeId = badge.id;
            State.loadout.RemoveEquipped(GearSlot.Charm);
            State.gearEffects.RemoveAll(effect => effect.gearId == badge.id);
            StatusCue(null, GameText.Get("gear.badgeBroke", "Substitute badge broke. Survived at 1 HP."));
            return State.health - 1;
        }

        private void ApplyItemEffects(ItemEffect[] effects, ItemEffectTrigger trigger, Vector2Int target, string source, int depth = 0)
        {
            foreach (ItemEffect effect in effects)
            {
                if (effect == null || effect.trigger != trigger || !MeetsCondition(effect.condition) ||
                    !effect.HasEffect)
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
                    case ItemEffectKind.HealOverTime when State.health > 0:
                        ExpeditionStatus.Merge(Statuses(null), StatusKind.Regeneration, effect.amount, effect.durationTurns);
                        break;
                    case ItemEffectKind.DirectDamage when EnemyAt(target) is EnemyProgress enemy:
                        HurtEnemy(enemy, ExpeditionDamage.Resolve(effect.amount, EnemyDefense(enemy)), source: source);
                        break;
                    case ItemEffectKind.InvestigateNoise:
                        StartNoiseInvestigation(target, effect.amount);
                        break;
                    case ItemEffectKind.RevealExit:
                        Current.exitRoomRevealed = true;
                        break;
                    case ItemEffectKind.RecallInvestigators:
                        Emit(RoomCue.Switch, target, GameText.Get("field.backToPosts", "Return to your stations."));
                        foreach (EnemyProgress investigator in Current.enemies)
                            if (investigator.health > 0 && !investigator.chasing && investigator.investigateUntil > 0)
                                investigator.investigateUntil = 0;
                        break;
                    case ItemEffectKind.RevealFalseExit:
                        MarkFalseExit();
                        break;
                    case ItemEffectKind.TemporaryHealth:
                        State.temporaryHealth = Mathf.Max(State.temporaryHealth, Mathf.Clamp(effect.amount, 0, 999));
                        State.temporaryHealthUntil = EffectExpires(effect);
                        break;
                    case ItemEffectKind.DirectDamageChange:
                        State.directDamageChange = Mathf.Clamp(effect.amount, -999, 999);
                        State.directDamageUntil = EffectExpires(effect);
                        break;
                    case ItemEffectKind.TerrainResistance:
                        State.terrainResistanceUntil = EffectExpires(effect);
                        break;
                    case ItemEffectKind.EchoLocation:
                        State.echoUntil = EffectExpires(effect);
                        StartNoiseInvestigation(target, effect.durationTurns);
                        break;
                }
            }
        }

        private int EffectExpires(ItemEffect effect) => State.turn + Mathf.Clamp(effect.durationTurns, 1, 99);

        private int DirectDamageModifier => State.directDamageUntil > 0 && State.turn <= State.directDamageUntil
            ? State.directDamageChange : 0;

        private bool ResistsTerrain => State.terrainResistanceUntil > 0 && State.turn <= State.terrainResistanceUntil;

        public bool EchoActive => State.echoUntil > 0 && State.turn <= State.echoUntil;

        private int SpendTemporaryHealth(int damage)
        {
            int absorbed = Mathf.Min(damage, State.temporaryHealth);
            State.temporaryHealth -= absorbed;
            return damage - absorbed;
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
