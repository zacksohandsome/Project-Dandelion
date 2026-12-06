using System;
using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionTurns
    {
        private static readonly Vector2Int[] StatusDirections =
        {
            Vector2Int.up, Vector2Int.one, Vector2Int.right, new(1, -1),
            Vector2Int.down, -Vector2Int.one, Vector2Int.left, new(-1, 1)
        };

        public int PlayerEvasion => Mathf.Clamp((Tuned ? Mathf.Clamp(tuning.playerEvasion, 0, 50) : 0) +
            ExpeditionStatus.Modifier(State.statuses, StatusKind.EvasionUp, StatusKind.EvasionDown), 0, 100);

        public IEnumerable<StatusResistance> Resistances(EnemyKind kind) =>
            tuning == null ? Enumerable.Empty<StatusResistance>() :
            tuning.ForEnemy(kind)?.resistances ?? Enumerable.Empty<StatusResistance>();

        private List<ExpeditionStatus> Statuses(EnemyProgress enemy) => enemy == null
            ? State.statuses ??= new List<ExpeditionStatus>()
            : enemy.statuses ??= new List<ExpeditionStatus>();

        private void ApplyStatus(StatusEffect effect, Vector2Int? target)
        {
            if (effect == null)
                return;
            EnemyProgress enemy = null;
            if (effect.target == StatusTarget.Target && target is Vector2Int cell && cell != State.player)
            {
                enemy = EnemyAt(cell);
                if (enemy == null)
                    return;
            }
            else if (effect.target == StatusTarget.Target && !target.HasValue)
                return;

            if (enemy == null && State.health == 0)
                return;
            List<ExpeditionStatus> statuses = Statuses(enemy);
            if (effect.operation != StatusOperation.Apply)
            {
                if (!Chance(effect.chance))
                    return;
                int removed = statuses.RemoveAll(status => effect.operation switch
                {
                    StatusOperation.Remove => status.kind == effect.kind,
                    StatusOperation.ClearDebuffs => !ExpeditionStatus.IsBuff(status.kind),
                    StatusOperation.ClearBuffs => ExpeditionStatus.IsBuff(status.kind),
                    StatusOperation.ClearAll => true,
                    _ => false
                });
                bool clearedTemporary = enemy == null && effect.operation == StatusOperation.ClearAll && ClearTemporaryEffects();
                if (removed > 0 || clearedTemporary)
                    StatusCue(enemy, GameText.Get("status.cleared", "{0}: statuses cleared", StatusSubject(enemy).Name));
                return;
            }

            if (!Chance(effect.chance))
                return;
            if (enemy == null && effect.kind == StatusKind.Poison && Chance(ArmorBalance?.poisonResistance ?? 0))
            {
                StatusCue(null, GameText.Get("status.resisted", "{0} resisted {1}", StatusSubject(null).Name, ExpeditionStatus.NameOf(effect.kind)));
                return;
            }
            StatusResistance resistance = enemy == null ? null :
                Resistances(enemy.kind).FirstOrDefault(rule => rule != null && rule.kind == effect.kind);
            if (resistance?.immune == true)
            {
                StatusCue(enemy, GameText.Get("status.immune", "{0} is immune to {1}", StatusSubject(enemy).Name, ExpeditionStatus.NameOf(effect.kind)));
                return;
            }
            if (resistance != null && Chance(resistance.percent))
            {
                StatusCue(enemy, GameText.Get("status.resisted", "{0} resisted {1}", StatusSubject(enemy).Name, ExpeditionStatus.NameOf(effect.kind)));
                return;
            }
            ExpeditionStatus.Merge(statuses, effect.kind, effect.strength, effect.turns);
            StatusCue(enemy, GameText.Get("status.applied", "{0}: {1}", StatusSubject(enemy).Name, ExpeditionStatus.NameOf(effect.kind)));
        }

        // 重啟與仿冒噴霧也清除試用品和地形造成的暫時效果。裝備提供的常駐能力值仍隨配裝生效。
        private bool ClearTemporaryEffects()
        {
            bool hadEffects = State.temporaryHealth > 0 || DirectDamageModifier != 0 || ResistsTerrain ||
                EchoActive || State.slideTurns > 0;
            State.temporaryHealth = 0;
            State.temporaryHealthUntil = 0;
            State.directDamageChange = 0;
            State.directDamageUntil = 0;
            State.terrainResistanceUntil = 0;
            State.echoUntil = 0;
            State.slideTurns = 0;
            return hadEffects;
        }

        private bool Chance(int percent) => percent >= 100 || (percent > 0 && State.Roll(100) < percent);

        private static JournalSubject StatusSubject(EnemyProgress enemy) => enemy == null
            ? JournalSubject.Text("You") : JournalSubject.Enemy(enemy.kind);

        private void StatusCue(EnemyProgress enemy, string label)
        {
            Emit(RoomCue.Status, enemy == null ? State.player : enemy.position, label, silent: true,
                actorIndex: enemy?.placement ?? -1);
            Message = label;
        }

        private bool Paralyzed(EnemyProgress enemy)
        {
            if (!Chance(ExpeditionStatus.Strength(Statuses(enemy), StatusKind.Paralysis)))
                return false;
            StatusCue(enemy, GameText.Get("status.skip", "{0}: paralyzed, action skipped", StatusSubject(enemy).Name));
            return true;
        }

        private Vector2Int ConfusedDirection(ExpeditionAction action, Vector2Int original)
        {
            if (action is not (ExpeditionAction.Move or ExpeditionAction.Attack) ||
                !Chance(ExpeditionStatus.Strength(State.statuses, StatusKind.Confusion)))
                return original;
            Vector2Int[] alternatives = StatusDirections.Where(offset => offset != original &&
                (action == ExpeditionAction.Move ? CanWalk(offset) : IsAimingTimedTrap
                    ? CanAimTimedTrapAt(State.player + offset) : AttackCells(offset).Any())).ToArray();
            if (alternatives.Length == 0)
                return original;
            StatusCue(null, GameText.Get("status.confused", "{0}: confusion changes the action", StatusSubject(null).Name));
            return alternatives[State.Roll(alternatives.Length)];
        }

        private bool ConfusedEnemyAction(EnemyProgress enemy)
        {
            if (!Chance(ExpeditionStatus.Strength(enemy.statuses, StatusKind.Confusion)))
                return false;
            Vector2Int[] steps = StatusDirections.Where(offset => CanMoveEnemy(enemy, offset)).ToArray();
            bool canStrike = enemy.kind is not (EnemyKind.PalletTug or EnemyKind.GiantShawarma) &&
                GridGeometry.Distance(EnemyFootprint.ClosestCell(enemy, State.player), State.player) == 1 &&
                GridGeometry.ClearLine(EnemyFootprint.ClosestCell(enemy, State.player), State.player, Board.Blocks);
            int count = steps.Length + (canStrike ? 1 : 0);
            StatusCue(enemy, GameText.Get("status.confused", "{0}: confusion changes the action", StatusSubject(enemy).Name));
            if (count == 0)
                return true;
            int chosen = State.Roll(count);
            if (chosen < steps.Length)
                TryMoveEnemy(enemy, steps[chosen]);
            else
                TryEnemyStrike(enemy, 1);
            return true;
        }

        private void EndStatusOpportunity(EnemyProgress enemy, ExpeditionStatus[] startingStatuses)
        {
            List<ExpeditionStatus> statuses = Statuses(enemy);
            int poison = startingStatuses.Any(status => status.kind == StatusKind.Poison)
                ? ExpeditionStatus.Strength(statuses, StatusKind.Poison) : 0;
            if (poison > 0)
            {
                if (enemy == null && State.health > 0)
                    DamagePlayer(JournalSubject.Text("Poison"), poison);
                else if (enemy != null && enemy.health > 0)
                    HurtEnemy(enemy, poison, source: "Poison");
            }
            if (enemy == null && State.health > 0 && startingStatuses.Any(status => status.kind == StatusKind.Regeneration))
            {
                int regeneration = ExpeditionStatus.Strength(statuses, StatusKind.Regeneration);
                int recovery = Mathf.Min(regeneration, State.HealthLimit - State.health);
                if (recovery > 0)
                {
                    Recover(recovery);
                    Emit(RoomCue.Recover, State.player, GameText.Get("field.regeneration", "Recovered {0} HP", recovery));
                }
            }
            foreach (ExpeditionStatus status in startingStatuses)
                if (statuses.Contains(status) && --status.remaining == 0)
                    statuses.Remove(status);
        }

        private bool PlayerOpportunity(Func<bool> perform, bool canAttempt, bool leaveFloor = false)
        {
            feedback.Clear();
            waitedThisTurn = false;
            chain = new ReactionChain();
            ExpeditionStatus[] startingStatuses = Statuses(null).ToArray();
            int randomBefore = State.randomState;
            bool interrupted = canAttempt && Paralyzed(null);
            if (!interrupted && !perform())
            {
                State.randomState = randomBefore;
                return false;
            }
            if (State.health > 0)
                TriggerGearEffects(GearEffectTrigger.TurnEnd);
            EndStatusOpportunity(null, startingStatuses);
            EndTurn(leaveFloor && !interrupted);
            return true;
        }

        private void EnemyOpportunity(EnemyProgress enemy)
        {
            if (UsesSafeAreas && Board.InRefuge(State.player))
            {
                enemy.warning.Clear();
                enemy.chasing = false;
                if (!IsBoss(enemy.kind) && !Paralyzed(enemy) && Array.IndexOf(Behaviors(enemy), EnemyBehavior.Patrol) >= 0)
                    Patrol(enemy);
                return;
            }
            if (IsBoss(enemy.kind) && !Current.enteredBossArea)
                return;

            // 遠處未揭露的敵人只走既有巡邏路線。已開始的追擊、預警及狀態仍要依回合結算。
            if (!enemy.chasing && enemy.investigateUntil == 0 && enemy.warning.Count == 0 &&
                !enemy.recovering && !enemy.recoveringFromStrike && (enemy.statuses == null || enemy.statuses.Count == 0) &&
                GridGeometry.Distance(EnemyFootprint.ClosestCell(enemy, State.player), State.player) > DetectionRange(enemy) &&
                !Board.IsVisible(Current, enemy.position))
            {
                if (Array.IndexOf(Behaviors(enemy), EnemyBehavior.Patrol) >= 0)
                    Patrol(enemy);
                return;
            }
            ExpeditionStatus[] startingStatuses = Statuses(enemy).ToArray();
            if (!Paralyzed(enemy))
                ActEnemy(enemy);
            else if (enemy.kind == EnemyKind.RepairSpider && enemy.warning.Count > 0)
            {
                enemy.specialTarget = -1;
                enemy.warning.Clear();
                Emit(RoomCue.Recover, enemy.position, GameText.Get("field.repairInterrupted", "Repair interrupted."),
                    silent: true, actorIndex: enemy.placement).warning = Array.Empty<Vector2Int>();
            }
            EndStatusOpportunity(enemy, startingStatuses);
        }

        private void RestoreStatuses()
        {
            foreach (FloorProgress floor in State.floors)
            {
                floor.frost ??= new List<FrostCell>();
                foreach (EnemyProgress enemy in floor.enemies)
                {
                    if (enemy.dazedUntilTurn > State.turn && enemy.evasionPenalty > 0)
                        ExpeditionStatus.Merge(Statuses(enemy), StatusKind.EvasionDown, enemy.evasionPenalty, enemy.dazedUntilTurn - State.turn);
                    enemy.dazedUntilTurn = 0;
                    enemy.evasionPenalty = 0;
                }
            }
        }
    }
}
