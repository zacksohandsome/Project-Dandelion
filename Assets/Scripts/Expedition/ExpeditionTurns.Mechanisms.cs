using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionTurns
    {
        private ReactionChain chain;

        private FloorMechanisms Mechanisms => Current.mechanisms;
        public bool CanPlaceTrap => Board.SupportsTraps && State.loadout != null &&
            State.loadout.HasMaterial(CargoKind.ClipTrap);

        public bool WillTriggerOnEntry(Vector2Int cell) => Board.Hazard == cell || Current.Traps.Contains(cell) ||
            (Mechanisms != null && Board.CrateSwitch == cell && Board.DropPlate.HasValue);

        public readonly struct MechanismInspection
        {
            public readonly string Text;
            public readonly Vector2Int? Target;
            public readonly bool Wide;

            public MechanismInspection(string text, Vector2Int? target, bool wide = false)
            {
                Text = text;
                Target = target;
                Wide = wide;
            }
        }

        public MechanismInspection InspectMechanism(Vector2Int cell)
        {
            if (!Board.IsDiscovered(Current, cell) && !Board.IsExposedBorder(Current, cell))
                return default;
            if (Board.Hazard == cell)
                return new MechanismInspection(GameText.Get("field.inspectHazard",
                    "Floor press · Steps cause {0} base damage on this tile.", FieldBalance.floorHazardDamage), cell);
            if (Current.Traps.Contains(cell))
                return new MechanismInspection(GameText.Get("field.inspectClipTrap",
                    "Clip trap · Triggers once when stepped on by either side. {0}",
                    ItemEffectText.Describe(ItemCatalog.Current.Effects(CargoKind.ClipTrap))), cell);
            if (Mechanisms != null && Board.CrateSwitch == cell && Board.DropPlate is Vector2Int drop)
                return new MechanismInspection(GameText.Get("field.inspectSidePressSwitch",
                    "Pressure switch · A step or crate closes the linked side press for {0} base damage.", FieldBalance.dropPlateDamage), drop);
            if (Mechanisms != null && Board.DropPlate == cell)
                return new MechanismInspection(GameText.Get("field.inspectSidePress",
                    "Side press · The linked switch closes both jaws on this tile for {0} base damage.", FieldBalance.dropPlateDamage), cell);
            if (Board.HeavySwitch == cell)
                return Current.heavyPressUsed
                    ? new MechanismInspection(GameText.Get("field.pressSpent", "Heavy press · Already activated."), null)
                    : new MechanismInspection(GameText.Get("field.inspectHeavySwitch",
                        "Heavy press lever · Activate with E or a click. One use, {0} tiles, {1} base damage.",
                        FieldBalance.heavyPressRange, FieldBalance.heavyPressDamage), Board.Hazard ?? cell, true);
            return default;
        }

        public IEnumerable<Vector2Int> MechanismTargets(MechanismInspection inspection)
        {
            if (inspection.Target is not Vector2Int target)
                yield break;
            if (inspection.Wide)
            {
                foreach (Vector2Int cell in PressAreaAround(target))
                    yield return cell;
            }
            else if (Board.IsDiscovered(Current, target) || Board.IsExposedBorder(Current, target))
                yield return target;
        }

        private struct ReactionChain
        {
            public bool firedSwitch;
        }

        private static bool MechanismsFit(ExpeditionBoard board, FloorMechanisms mechanisms, bool enabled)
        {
            if ((mechanisms != null) != (enabled && board.HasMechanisms))
                return false;
            if (mechanisms == null)
                return true;
            if (board.Blocks(mechanisms.crate) || board.InRefuge(mechanisms.crate) || mechanisms.crate == board.Exit)
                return false;
            return mechanisms.traps.TrueForAll(cell => !board.Blocks(cell) && !board.InRefuge(cell) && cell != board.Exit);
        }

        private bool HasCrate(Vector2Int cell) => Mechanisms?.crate == cell;

        private bool CanPushCrate(Vector2Int direction)
        {
            Vector2Int from = Mechanisms.crate;
            bool BlocksCrate(Vector2Int cell) => Board.Blocks(cell) || Board.InRefuge(cell) || cell == Board.Exit ||
                cell == State.player || EnemyAt(cell) != null;
            return GridGeometry.CanStep(from, from + direction, BlocksCrate);
        }

        private bool PushCrate(Vector2Int direction, int depth)
        {
            if (!CanPushCrate(direction))
                return false;

            Vector2Int target = Mechanisms.crate + direction;
            Mechanisms.crate = target;
            Travel(target, direction, ExpeditionTravel.Crate);
            Message = "Crate moved.";
            React(target, depth);
            return true;
        }

        private CargoKind? FieldSupplyAt(Vector2Int cell)
        {
            if (Mechanisms == null)
                return null;
            if (cell == Board.DecoySupply && !Mechanisms.decoyTaken)
                return CargoKind.CounterfeitRecoveryPotion;
            if (cell == Board.RecoverySupply && !Mechanisms.recoveryTaken)
                return CargoKind.RecoveryPotion;
            if (cell == Board.PowderSupply && !Mechanisms.powderTaken)
                return CargoKind.DullingPowder;
            return cell == Board.TrapSupply && !Mechanisms.supplyTaken ? CargoKind.ClipTrap : null;
        }

        private bool CollectMechanismPickup()
        {
            Vector2Int cell = State.player;
            if (FieldSupplyAt(cell) is not CargoKind item)
                return false;
            int quantity = ItemCatalog.Current.PickupQuantity(item);
            if (State.loadout == null || !State.loadout.AddMaterial(item, quantity))
            {
                Message = "The backpack is full.";
                return false;
            }
            MarkFieldSupplyTaken(item);
            var change = new ExpeditionItemChange(item, quantity);
            return PickedUp(change.Description, change);
        }

        private void MarkFieldSupplyTaken(CargoKind item)
        {
            switch (item)
            {
                case CargoKind.CounterfeitRecoveryPotion: Mechanisms.decoyTaken = true; break;
                case CargoKind.RecoveryPotion: Mechanisms.recoveryTaken = true; break;
                case CargoKind.DullingPowder: Mechanisms.powderTaken = true; break;
                case CargoKind.ClipTrap: Mechanisms.supplyTaken = true; break;
            }
        }

        public bool CanPlaceTrapAt(Vector2Int target)
        {
            return TrapPlacementMessage(target) == null;
        }

        private bool PlaceTrap(Vector2Int target)
        {
            string blocked = TrapPlacementMessage(target);
            if (blocked != null)
            {
                Message = blocked;
                return false;
            }
            State.loadout.SpendMaterial(CargoKind.ClipTrap);
            Current.Traps.Add(target);
            Emit(RoomCue.Trap, target, "Clip trap placed", item: new ExpeditionItemChange(CargoKind.ClipTrap, -1));
            Message = "Clip trap placed. It can hit either side.";
            return true;
        }

        public string TrapPlacementMessage(Vector2Int target)
        {
            if (!Board.SupportsTraps) return GameText.Get("field.trapFloor", "Traps are unavailable on this floor.");
            if (!CanPlaceTrap) return GameText.Get("field.trapMissing", "No clip trap is available.");
            return TrapPositionProblem(target);
        }

        private string TrapPositionProblem(Vector2Int target)
        {
            if (Board.InRefuge(target)) return GameText.Get("field.trapRefuge", "Cannot place a trap in the safe area.");
            if (target == Board.Exit) return GameText.Get("field.trapExit", "Cannot place a trap on the exit.");
            if (GridGeometry.Distance(State.player, target) != 1 || !PlayerCanStep(target))
                return GameText.Get("field.trapReach", "Choose a reachable adjacent tile.");
            if (GroundLootAt(target).Any()) return GameText.Get("field.trapOccupiedByLoot", "Cannot place a trap on a tile with items.");
            if (HasCrate(target) || EnemyAt(target) != null || Current.Traps.Contains(target) || Current.timedTrap?.cell == target)
                return GameText.Get("field.trapBlocked", "Something already occupies this tile.");
            return null;
        }

        public bool IsAimingTimedTrap => State.loadout?.weapon is Gear gear && ItemCatalog.Current.Balance(gear.kind).timedTrapDamage > 0;

        public bool CanAimTimedTrapAt(Vector2Int cell) => Current.timedTrap == null && TrapPositionProblem(cell) == null;

        public IEnumerable<Vector2Int> PendingTrapWarning() => Current.timedTrap is TimedFieldTrap trap
            ? TimedTrapCells(trap.source, trap.cell) : System.Array.Empty<Vector2Int>();

        public IEnumerable<Vector2Int> TimedTrapCells(GearKind gear, Vector2Int center) =>
            TimedTrapCells(gear, center, BlocksPlayerAttack);

        // 倉庫預覽使用相同的作用格。出勤時傳入阻擋規則，遇牆即截斷該方向。
        public static IEnumerable<Vector2Int> TimedTrapCells(GearKind gear, Vector2Int center,
            System.Func<Vector2Int, bool> blocks = null)
        {
            int range = Mathf.Clamp(ItemCatalog.Current.Balance(gear).timedTrapRange, 1, 6);
            yield return center;
            foreach (Vector2Int direction in new[] { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down })
                for (int distance = 1; distance <= range; distance++)
                {
                    Vector2Int cell = center + direction * distance;
                    if (blocks?.Invoke(cell) == true)
                        break;
                    yield return cell;
                }
        }

        private bool PlaceTimedTrap(Gear gear, Vector2Int target)
        {
            Message = Current.timedTrap != null ? GameText.Get("field.stampExists", "A return stamp is already armed.") :
                TrapPositionProblem(target);
            if (Message != null)
                return false;
            int delay = Mathf.Clamp(ItemCatalog.Current.Balance(gear.kind).timedTrapDelay, 1, 6);
            Current.timedTrap = new TimedFieldTrap { source = gear.kind, cell = target, triggerTurn = State.turn + delay + 1 };
            Message = GameText.Get("field.stampPlaced", "Return stamp armed.");
            Emit(RoomCue.Trap, target, Message).returnStampCue = true;
            return true;
        }

        private void TriggerTimedTrap()
        {
            TimedFieldTrap trap = Current.timedTrap;
            if (trap == null || trap.triggerTurn > State.turn)
                return;
            Current.timedTrap = null;
            string label = GameText.Get("field.stampTriggered", "Return stamp triggered.");
            Emit(RoomCue.Trap, trap.cell, label).returnStampCue = true;
            int damage = ItemCatalog.Current.Balance(trap.source).timedTrapDamage;
            var hit = new HashSet<EnemyProgress>();
            foreach (Vector2Int cell in TimedTrapCells(trap.source, trap.cell))
                if (State.player == cell || (EnemyAt(cell) is EnemyProgress enemy && hit.Add(enemy)))
                    DamageAt(cell, damage, 0, label);
        }

        private void React(Vector2Int cell, int depth)
        {
            if (Mechanisms != null && cell == Board.CrateSwitch && !chain.firedSwitch && Board.DropPlate is Vector2Int plate)
            {
                chain.firedSwitch = true;
                TriggerGearEffects(GearEffectTrigger.SwitchFired);
                Emit(RoomCue.Switch, cell, "Switch pressed");
                Emit(RoomCue.Plate, plate, "Side press closed", multiplier: ChainMultiplier(depth + 1));
                Message = GameText.Get("field.sidePressFired", "Switch pressed. The side press closed.");
                DamageAt(plate, FieldBalance.dropPlateDamage, depth + 1, "Side press");
            }
            if (Current.Traps.Remove(cell))
            {
                Emit(RoomCue.Trap, cell, "Clip trap triggered");
                Message = "Clip trap triggered.";
                ApplyItemEffects(ItemCatalog.Current.Effects(CargoKind.ClipTrap), ItemEffectTrigger.TrapTriggered, cell, "Clip trap", depth);
            }
        }

        private void DamageAt(Vector2Int cell, int damage, int depth, string source)
        {
            float multiplier = ChainMultiplier(depth);
            if (cell == State.player)
                HurtPlayer(JournalSubject.Text(source), damage, true, multiplier);
            else if (EnemyAt(cell) is EnemyProgress enemy)
                HurtEnemy(enemy, ExpeditionDamage.Resolve(damage, EnemyDefense(enemy), multiplier: multiplier), multiplier, source);
        }

        private float ChainMultiplier(int depth)
        {
            float bonus = GearEffectStrength(GearEffectKind.ChainIncrease);
            return Mathf.Min(FieldBalance.chainMultiplierCap, 1f + depth * (FieldBalance.chainIncreasePerLink + bonus));
        }

        private void PushEnemy(EnemyProgress enemy, Vector2Int direction, bool heavy, int depth)
        {
            if (direction == Vector2Int.zero || !EnemyFootprint.CanBePushed(enemy, heavy))
                return;

            Vector2Int prior = enemy.position;
            Vector2Int target = prior + direction;
            if (!EnemyFootprint.Fits(enemy, target, cell => BlocksEnemy(enemy, cell)))
                return;
            if (Mechanisms != null && EnemyFootprint.Occupies(enemy, target, Mechanisms.crate) &&
                !PushCrate(direction, depth + 1))
                return;

            if (enemy.health > 0)
            {
                enemy.warning.Clear();
                MoveEnemyAndReact(enemy, target, depth, ExpeditionTravel.Shove);
            }
        }

        private void MoveEnemyAndReact(EnemyProgress enemy, Vector2Int target, int depth, ExpeditionTravel travel)
        {
            Vector2Int prior = enemy.position;
            // 迷霧中的普通移動只更新資料。踏上機關或陷阱時仍照常結算。
            if (travel != ExpeditionTravel.Step || Board.IsDiscovered(Current, prior) || Board.IsDiscovered(Current, target))
            {
                ExpeditionEvent step = Travel(target, target - prior, travel, enemy.placement);
                if (travel == ExpeditionTravel.Shove)
                    step.warning = System.Array.Empty<Vector2Int>();
            }
            enemy.position = target;
            foreach (Vector2Int cell in EnemyFootprint.EnteredCells(enemy, prior))
            {
                if (enemy.health <= 0 || State.health <= 0)
                    break;
                React(cell, depth);
            }
        }
    }
}
