using System;
using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionTurns
    {
        public static bool IsBoss(EnemyKind kind) => kind is EnemyKind.GiantShawarma or EnemyKind.SortingMainframe or
            EnemyKind.FreezerKing or EnemyKind.SecondReturnCabinet;

        private DistrictFloorLayout GeneratedFloor => State.layoutRevision == 2 ? State.generatedLayout[State.floor] : null;
        public IEnumerable<Vector2Int> Conveyor => GeneratedFloor?.conveyor ?? Array.Empty<Vector2Int>();
        public IEnumerable<Vector2Int> Ice => (GeneratedFloor?.ice ?? Array.Empty<Vector2Int>()).Concat(
            Current.frost.Where(frost => frost.expires >= State.turn).Select(frost => frost.cell));

        private bool IceAt(Vector2Int cell) => Ice.Contains(cell);

        private bool ActDistrictEnemy(EnemyProgress enemy, bool seesPlayer, int range)
        {
            switch (enemy.kind)
            {
                case EnemyKind.SortingMainframe:
                    Vector2Int[] sortingArea = Conveyor.ToArray();
                    if (Board.InBossArea(State.player) && !sortingArea.Contains(State.player))
                        sortingArea = sortingArea.Append(State.player).ToArray();
                    WarnSpecial(enemy, WithSafeStep(sortingArea), Current.conveyorReversed ? Vector2Int.right : Vector2Int.left);
                    return true;
                case EnemyKind.FreezerKing:
                    int side = enemy.specialPhase % 2 == 0 ? -1 : 1;
                    Vector2Int[] breathArea = SpecialArea(enemy.position, 3).Where(cell =>
                        Board.InBossArea(cell) && Math.Sign(cell.x - enemy.position.x) == side).ToArray();
                    WarnSpecial(enemy, WithSafeStep(breathArea), new Vector2Int(side, 0));
                    return true;
                case EnemyKind.SecondReturnCabinet:
                    if (enemy.specialReadyTurn > State.turn)
                        return true;
                    Vector2Int? bait = SpecialArea(State.player, 1).Where(cell =>
                        cell != State.player && Board.InBossArea(cell) && cell != Board.Exit && EnemyAt(cell) == null &&
                        !HasCrate(cell) && !GroundLootAt(cell).Any()).Select(cell => (Vector2Int?)cell).FirstOrDefault();
                    if (bait is Vector2Int origin)
                    {
                        GroundItems.Add(new GroundCargo
                        {
                            cell = origin,
                            stack = new CargoStack { kind = CargoKind.CounterfeitRecoveryPotion, quantity = 1 }
                        });
                        WarnSpecial(enemy, SpecialArea(origin, 1), GridGeometry.Direction(origin - enemy.position));
                    }
                    return true;
                case EnemyKind.RepairSpider:
                    return RepairFriend(enemy);
                case EnemyKind.JokeVendor when seesPlayer:
                    WarnSpecial(enemy, SpecialArea(State.player, 1), GridGeometry.Direction(State.player - enemy.position));
                    return true;
                case EnemyKind.ReverseExitLight when seesPlayer:
                    Vector2Int direction = GridGeometry.Direction(State.player - enemy.position);
                    WarnSpecial(enemy, SpecialArea(enemy.position, 4).Where(cell => GridGeometry.Direction(cell - enemy.position) == direction), direction);
                    return true;
                case EnemyKind.UncountedMannequin:
                    if (seesPlayer)
                    {
                        if (range == 1)
                            TryEnemyStrike(enemy, range);
                        return true;
                    }
                    return Pursue(enemy);
                case EnemyKind.UnclaimedParcel when seesPlayer && range <= 2:
                    enemy.revealed = true;
                    WarnSpecial(enemy, new[] { State.player }, GridGeometry.Direction(State.player - enemy.position));
                    return true;
                case EnemyKind.UnclaimedParcel when !enemy.revealed:
                    enemy.chasing = false;
                    return true;
                default:
                    return false;
            }
        }

        private IEnumerable<Vector2Int> SpecialArea(Vector2Int origin, int range)
        {
            for (int x = -range; x <= range; x++)
                for (int y = -range; y <= range; y++)
                {
                    var cell = origin + new Vector2Int(x, y);
                    if (!BlocksPursuit(cell) && GridGeometry.ClearLine(origin, cell, BlocksPursuit))
                        yield return cell;
                }
        }

        private void WarnSpecial(EnemyProgress enemy, IEnumerable<Vector2Int> cells, Vector2Int direction)
        {
            enemy.warningOrigin = enemy.position;
            enemy.warning.AddRange(cells);
            if (enemy.warning.Count == 0)
                return;
            Emit(RoomCue.Warning, enemy.position, GameText.Get("field.specialWarning", "{0} is preparing an action.", Name(enemy.kind)),
                motion: ActorMotion.Windup, actorIndex: enemy.placement, direction: direction).warning = enemy.warning.ToArray();
        }

        private IEnumerable<Vector2Int> WithSafeStep(Vector2Int[] area)
        {
            if (!area.Contains(State.player))
                return area;
            Vector2Int? escape = null;
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0)
                        continue;
                    var direction = new Vector2Int(x, y);
                    Vector2Int step = State.player + direction;
                    if (!PlayerCanStep(step) || EnemyAt(step) != null || HasCrate(step))
                        continue;
                    Vector2Int landing = step + direction;
                    if (step != Board.Exit && (State.slideTurns > 0 || !ResistsTerrain && IceAt(step)) &&
                        GridGeometry.CanStep(step, landing, Board.Blocks) && Board.InBossArea(landing) &&
                        EnemyAt(landing) == null && !HasCrate(landing))
                        step = landing;
                    if (!area.Contains(step))
                        return area;
                    escape ??= step;
                }
            }
            return area.Where(cell => cell != (escape ?? State.player));
        }

        private bool ResolveDistrictWarning(EnemyProgress enemy)
        {
            if (enemy.kind is EnemyKind.PalletTug or EnemyKind.GiantShawarma)
                return false;
            Vector2Int[] area = enemy.warning.ToArray();
            enemy.warning.Clear();
            Vector2Int direction = enemy.kind == EnemyKind.FreezerKing
                ? (enemy.specialPhase % 2 == 0 ? Vector2Int.left : Vector2Int.right) : Vector2Int.zero;
            Emit(RoomCue.Recover, enemy.position, "", silent: true, motion: ActorMotion.Recover,
                actorIndex: enemy.placement, direction: direction).warning = Array.Empty<Vector2Int>();

            switch (enemy.kind)
            {
                case EnemyKind.RepairSpider:
                    FinishRepair(enemy);
                    break;
                case EnemyKind.SortingMainframe:
                    if (area.Contains(State.player))
                        HurtPlayer(JournalSubject.Enemy(enemy.kind), FieldBalance.sortingPulseDamage, environment: true);
                    Current.conveyorReversed = !Current.conveyorReversed;
                    MoveConveyor(Conveyor.ToArray());
                    break;
                case EnemyKind.FreezerKing:
                    if (area.Contains(State.player))
                        HurtPlayer(JournalSubject.Enemy(enemy.kind), FieldBalance.freezerBreathDamage, environment: true);
                    Current.frost.RemoveAll(frost => Board.InBossArea(frost.cell));
                    Freeze(area);
                    enemy.specialPhase ^= 1;
                    enemy.recovering = true;
                    break;
                case EnemyKind.JokeVendor:
                    Freeze(area);
                    break;
                case EnemyKind.ReverseExitLight:
                    if (area.Contains(State.player) && GridGeometry.ClearLine(enemy.position, State.player, BlocksPursuit))
                        ApplyStatus(new StatusEffect { kind = StatusKind.Confusion, strength = 50, turns = 2 }, State.player);
                    break;
                case EnemyKind.UnclaimedParcel:
                    if (area.Contains(State.player))
                        HurtPlayerDirect(enemy, 2);
                    break;
                case EnemyKind.SecondReturnCabinet:
                    if (area.Contains(State.player))
                        DamageAt(State.player, 3, 0, Name(enemy.kind));
                    enemy.specialReadyTurn = State.turn + 2;
                    break;
            }
            return true;
        }

        private bool RepairFriend(EnemyProgress spider)
        {
            EnemyProgress friend = Current.enemies.Where(enemy => enemy != spider &&
                (enemy.kind is EnemyKind.PalletTug or EnemyKind.TestRobot or EnemyKind.SortingMainframe) &&
                enemy.health > 0 && enemy.health < enemy.HealthLimit)
                .OrderBy(enemy => GridGeometry.Distance(spider.position, enemy.position)).FirstOrDefault();
            if (friend == null)
                return false;
            if (!InRepairReach(spider, friend))
                return StepToward(spider, friend.position);
            spider.specialTarget = friend.placement;
            WarnSpecial(spider, new[] { friend.position }, GridGeometry.Direction(friend.position - spider.position));
            return true;
        }

        private bool InRepairReach(EnemyProgress spider, EnemyProgress friend)
        {
            Vector2Int closest = EnemyFootprint.ClosestCell(friend, spider.position);
            return GridGeometry.Distance(spider.position, closest) <= 3 && GridGeometry.ClearLine(spider.position, closest, BlocksPursuit);
        }

        private void FinishRepair(EnemyProgress spider)
        {
            int target = spider.specialTarget;
            spider.specialTarget = -1;
            if (target < 0 || target >= Current.enemies.Count)
                return;
            EnemyProgress friend = Current.enemies[target];
            if (friend.health <= 0 || !InRepairReach(spider, friend))
                return;
            friend.health = Mathf.Min(friend.HealthLimit, friend.health + 3);
            Emit(RoomCue.Recover, friend.position, GameText.Get("field.repaired", "{0} was repaired.", Name(friend.kind)));
        }

        private void Freeze(IEnumerable<Vector2Int> area)
        {
            foreach (Vector2Int cell in area)
            {
                Current.frost.RemoveAll(entry => entry.cell == cell);
                Current.frost.Add(new FrostCell { cell = cell, expires = State.turn + 3 });
            }
        }

        private void MoveConveyor(Vector2Int[] area)
        {
            Vector2Int direction = Current.conveyorReversed ? Vector2Int.left : Vector2Int.right;
            if (Current.mechanisms != null && area.Contains(Current.mechanisms.crate))
                PushCrate(direction, 1);
            foreach (EnemyProgress enemy in Current.enemies)
                if (!IsBoss(enemy.kind) && enemy.health > 0 && area.Any(cell => EnemyFootprint.Occupies(enemy, cell)))
                    TryMoveEnemy(enemy, direction);
            Vector2Int target = State.player + direction;
            if (State.health > 0 && !ResistsTerrain && area.Contains(State.player) && PlayerCanStep(target) &&
                !HasCrate(target) && EnemyAt(target) == null)
                AdvancePlayer(target, direction);
        }
    }
}
