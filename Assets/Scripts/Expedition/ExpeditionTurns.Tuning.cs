using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionTurns
    {
        private static readonly EnemyBehavior[] DefaultBehavior = { EnemyBehavior.Strike, EnemyBehavior.Pursue };
        private static readonly ExpeditionFieldBalance DefaultFieldBalance = new();
        private readonly ExpeditionTuning tuning;

        private ExpeditionFieldBalance FieldBalance => tuning != null ? tuning.field : DefaultFieldBalance;
        private bool Tuned => tuning != null && (State.mechanismsRevision != 0 || State.layoutRevision == 2);
        public bool CanUsePowder => Tuned && State.loadout != null &&
            State.loadout.HasMaterial(CargoKind.DullingPowder);

        private EnemyBehavior[] Behaviors(EnemyProgress enemy) =>
            Tuned ? tuning.ForEnemy(enemy.kind)?.behaviorOrder ?? DefaultBehavior : DefaultBehavior;

        private void EnemyLogic(EnemyProgress enemy, bool seesPlayer, int range)
        {
            foreach (EnemyBehavior behavior in Behaviors(enemy))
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
            int configured = Tuned ? tuning.ForEnemy(enemy.kind)?.evasion ?? baseChance : baseChance;
            return Mathf.Clamp(Mathf.Clamp(configured, 0, 50) +
                ExpeditionStatus.Modifier(enemy.statuses, StatusKind.EvasionUp, StatusKind.EvasionDown), 0, 100);
        }

        public int EnemyDefense(EnemyProgress enemy) => Tuned ? Mathf.Max(0, tuning.ForEnemy(enemy.kind)?.defense ?? 0) : 0;

        public EnemyProgress VisibleEnemyAt(Vector2Int cell)
        {
            EnemyProgress enemy = EnemyAt(cell);
            return enemy != null && Board.IsDiscovered(Current, cell) && Board.IsDiscovered(Current, enemy.position) ? enemy : null;
        }

        private bool EnemyDodged(EnemyProgress enemy) => Tuned || enemy.kind == EnemyKind.Shawarma
            ? State.Roll(100) < EnemyEvasion(enemy) : Chance(EnemyEvasion(enemy));

        private void HurtPlayerDirect(EnemyProgress enemy, int damage)
        {
            if (Tuned ? State.Roll(100) < PlayerEvasion : Chance(PlayerEvasion))
            {
                var dodge = new JournalPhrase(JournalPhraseKind.PlayerDodged, JournalSubject.Enemy(enemy.kind));
                Message = dodge.Present("");
                Emit(RoomCue.Evade, State.player, "", silent: true, phrase: dodge);
            }
            else
                HurtPlayer(JournalSubject.Enemy(enemy.kind), Mathf.Max(0, damage +
                    ExpeditionStatus.Modifier(enemy.statuses, StatusKind.AttackUp, StatusKind.AttackDown)));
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
            EnemyKind targetKind = EnemyAt(target).kind;
            State.loadout.SpendMaterial(CargoKind.DullingPowder);
            ApplyItemEffects(ItemCatalog.Current.Effects(CargoKind.DullingPowder), ItemEffectTrigger.Use,
                target, "Dulling powder");
            Message = GameText.Get("field.powderUsed", "Used {0} on {1}.",
                CargoStack.MaterialName(CargoKind.DullingPowder), Name(targetKind));
            Emit(RoomCue.PickUp, target, Message, silent: true, item: new ExpeditionItemChange(CargoKind.DullingPowder, -1));
            return true;
        }
    }
}
