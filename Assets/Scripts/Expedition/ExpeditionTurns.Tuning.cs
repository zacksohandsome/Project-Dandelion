using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionTurns
    {
        private static readonly EnemyBehavior[] DefaultBehavior = { EnemyBehavior.Strike, EnemyBehavior.Pursue };
        private readonly ExpeditionTuning tuning;

        private bool Tuned => tuning != null && State.mechanismsRevision != 0;
        private CharmTuning Charm => Tuned && State.loadout?.charm is Gear item ? tuning.ForCharm(item.kind) : null;
        public bool CanUsePowder => Tuned && State.loadout != null &&
            State.loadout.HasMaterial(CargoKind.DullingPowder);
        public bool HasActiveCharm => State.waitAttackReady || (State.charmStacks > 0 &&
            (State.charmExpiryTurn == 0 || State.turn < State.charmExpiryTurn));

        private void EnemyLogic(EnemyProgress enemy, bool seesPlayer, int range)
        {
            EnemyBehavior[] order = Tuned ? tuning.ForEnemy(enemy.kind)?.behaviorOrder ?? DefaultBehavior : DefaultBehavior;
            foreach (EnemyBehavior behavior in order)
            {
                bool acted = behavior switch
                {
                    EnemyBehavior.Strike => seesPlayer && TryEnemyStrike(enemy, range),
                    EnemyBehavior.Pursue => Pursue(enemy),
                    EnemyBehavior.Patrol => Patrol(enemy),
                    EnemyBehavior.Wait => true,
                    _ => false
                };
                if (acted)
                    return;
            }
        }

        private bool TryEnemyStrike(EnemyProgress enemy, int range)
        {
            if (enemy.kind is EnemyKind.PalletTug or EnemyKind.GiantShawarma)
                return Warn(enemy);
            if (range != 1)
                return false;
            HurtPlayerDirect(enemy, enemy.kind == EnemyKind.TestRobot ? 3 : 1);
            return true;
        }

        private bool Patrol(EnemyProgress enemy)
        {
            Vector2Int[] route = Board.Enemies[enemy.placement].patrol;
            if (route == null || route.Length == 0)
                return false;
            int waypoint = enemy.patrolIndex % route.Length;
            if (enemy.position == route[waypoint])
                waypoint = (waypoint + 1) % route.Length;
            enemy.patrolIndex = waypoint;
            return StepToward(enemy, route[waypoint], fromAnchor: true);
        }

        public int EnemyEvasion(EnemyProgress enemy)
        {
            int baseChance = enemy.kind == EnemyKind.Shawarma ? 40 : 0;
            if (!Tuned)
                return baseChance;
            int reduction = enemy.dazedUntilTurn > State.turn ? tuning.powderReduction : 0;
            return Mathf.Clamp((tuning.ForEnemy(enemy.kind)?.evasion ?? baseChance) - reduction, 0, 50);
        }

        public int EnemyDefense(EnemyProgress enemy) => Tuned ? Mathf.Max(0, tuning.ForEnemy(enemy.kind)?.defense ?? 0) : 0;

        public EnemyProgress VisibleEnemyAt(Vector2Int cell)
        {
            EnemyProgress enemy = EnemyAt(cell);
            return enemy != null && Board.IsDiscovered(Current, cell) && Board.IsDiscovered(Current, enemy.position) ? enemy : null;
        }

        private bool EnemyDodged(EnemyProgress enemy) =>
            (Tuned || enemy.kind == EnemyKind.Shawarma) && State.Roll(100) < EnemyEvasion(enemy);

        private void HurtPlayerDirect(EnemyProgress enemy, int damage)
        {
            if (Tuned && State.Roll(100) < Mathf.Clamp(tuning.playerEvasion, 0, 50))
            {
                Message = $"You dodged the {Name(enemy.kind).ToLowerInvariant()}.";
                Emit(RoomCue.Evade, State.player, Message, silent: true);
            }
            else
                HurtPlayer(Name(enemy.kind), damage);
        }

        public bool CanUsePowderAt(Vector2Int target) => CanUsePowder && GridGeometry.Distance(State.player, target) == 1 &&
            VisibleEnemyAt(target) != null && GridGeometry.ClearLine(State.player, target, cell => Board.Blocks(cell) || HasCrate(cell));

        private bool UsePowder(Vector2Int target)
        {
            if (!CanUsePowderAt(target))
            {
                Message = "Choose a visible enemy next to you for dulling powder.";
                return false;
            }
            EnemyProgress enemy = EnemyAt(target);
            State.loadout.SpendMaterial(CargoKind.DullingPowder);
            enemy.dazedUntilTurn = State.turn + Mathf.Max(1, tuning.powderTurns) + 1;
            Message = $"{Name(enemy.kind)} has reduced evasion.";
            Emit(RoomCue.PickUp, target, Message, silent: true);
            return true;
        }

        private void ClearCharm()
        {
            State.charmStacks = 0;
            State.charmExpiryTurn = 0;
        }

        private void TriggerCharm(CharmTrigger trigger)
        {
            CharmTuning effect = Charm;
            if (effect == null || effect.trigger != trigger)
                return;
            bool active = HasActiveCharm;
            State.charmStacks = Mathf.Min(Mathf.Clamp(effect.stackCap, 1, 8), (active ? State.charmStacks : 0) + 1);
            if (!active || effect.refreshOnTrigger)
                State.charmExpiryTurn = effect.durationTurns > 0 ? State.turn + effect.durationTurns + 1 : 0;
        }

        private float CharmStrength(CharmEffect expectedEffect)
        {
            CharmTuning effect = Charm;
            if (!HasActiveCharm || effect == null || effect.effect != expectedEffect)
                return 0f;
            return (effect.strength + (int)State.loadout.charm.rarity * effect.rarityIncrease) * State.charmStacks;
        }

        private int ConsumeAttackBonus()
        {
            if (Tuned)
            {
                int bonus = Mathf.RoundToInt(CharmStrength(CharmEffect.NextAttack));
                if (Charm?.effect == CharmEffect.NextAttack)
                    ClearCharm();
                return bonus;
            }
            int legacy = State.waitAttackReady ? State.loadout?.charm?.AttackAfterWaiting ?? 0 : 0;
            State.waitAttackReady = false;
            return legacy;
        }
    }
}
