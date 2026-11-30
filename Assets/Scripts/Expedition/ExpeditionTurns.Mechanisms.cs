using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionTurns
    {
        private const float LinkIncrease = 0.25f;
        private const float ChainLimit = 2f;
        private ReactionChain chain;

        private FloorMechanisms Mechanisms => Current.mechanisms;
        public bool CanPlaceTrap => Mechanisms != null && State.loadout != null &&
            State.loadout.HasMaterial(CargoKind.ClipTrap);

        private sealed class ReactionChain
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

        private bool PushCrate(Vector2Int direction, int depth)
        {
            Vector2Int from = Mechanisms.crate;
            Vector2Int target = from + direction;
            bool BlocksCrate(Vector2Int cell) => Board.Blocks(cell) || Board.InRefuge(cell) || cell == Board.Exit ||
                cell == State.player || EnemyAt(cell) != null;
            if (!GridGeometry.CanStep(from, target, BlocksCrate))
                return false;

            Mechanisms.crate = target;
            Emit(RoomCue.Box, target, "Crate moved");
            Message = "Crate moved.";
            React(target, depth);
            return true;
        }

        private bool MechanismPickupAtPlayer() =>
            (State.player == Board.TrapSupply && !Mechanisms.supplyTaken) ||
            (State.player == Board.DecoySupply && !Mechanisms.decoyTaken) ||
            (State.player == Board.PowderSupply && !Mechanisms.powderTaken);

        private bool CollectMechanismPickup()
        {
            Vector2Int cell = State.player;
            if (cell == Board.DecoySupply)
            {
                Mechanisms.decoyTaken = true;
                Emit(RoomCue.Trap, cell, "Decoy triggered");
                DamageAt(cell, 3, 0, "Decoy supply");
                return true;
            }
            bool powder = cell == Board.PowderSupply;
            CargoKind item = powder ? CargoKind.DullingPowder : CargoKind.ClipTrap;
            if (State.loadout == null || !State.loadout.AddMaterial(item, 1))
            {
                Message = "The backpack is full.";
                return false;
            }
            if (powder)
                Mechanisms.powderTaken = true;
            else
                Mechanisms.supplyTaken = true;
            Emit(RoomCue.PickUp, cell, $"Packed {CargoStack.MaterialName(item).ToLowerInvariant()}");
            Message = powder ? "Packed dulling powder. Press G to target a nearby enemy." : "Packed a clip trap. Press T to choose a tile.";
            return true;
        }

        public bool CanPlaceTrapAt(Vector2Int target)
        {
            return CanPlaceTrap && GridGeometry.Distance(State.player, target) == 1 && PlayerCanStep(target) &&
                !Board.InRefuge(target) && target != Board.Exit && !HasCrate(target) && EnemyAt(target) == null &&
                !Mechanisms.traps.Contains(target) && (target != Board.TrapSupply || Mechanisms.supplyTaken) &&
                (target != Board.DecoySupply || Mechanisms.decoyTaken) && (target != Board.PowderSupply || Mechanisms.powderTaken);
        }

        private bool PlaceTrap(Vector2Int target)
        {
            if (!CanPlaceTrapAt(target))
            {
                Message = "A clip trap cannot be placed there.";
                return false;
            }
            State.loadout.SpendMaterial(CargoKind.ClipTrap);
            Mechanisms.traps.Add(target);
            Emit(RoomCue.Trap, target, "Clip trap placed");
            Message = "Clip trap placed. It can hit either side.";
            return true;
        }

        private void React(Vector2Int cell, int depth)
        {
            if (Mechanisms == null)
                return;

            if (cell == Board.CrateSwitch && !chain.firedSwitch && Board.DropPlate is Vector2Int plate)
            {
                chain.firedSwitch = true;
                TriggerCharm(CharmTrigger.SwitchFired);
                Emit(RoomCue.Switch, cell, "Switch pressed");
                Emit(RoomCue.Plate, plate, "Drop plate released");
                Message = "Switch pressed. The drop plate fired.";
                DamageAt(plate, 3, depth + 1, "Drop plate");
            }
            if (Mechanisms.traps.Remove(cell))
            {
                Emit(RoomCue.Trap, cell, "Clip trap triggered");
                Message = "Clip trap triggered.";
                DamageAt(cell, 2, depth, "Clip trap");
            }
        }

        private void DamageAt(Vector2Int cell, int damage, int depth, string source)
        {
            float multiplier = ChainMultiplier(depth);
            if (cell == State.player)
                HurtPlayer(source, damage, true, multiplier);
            else if (EnemyAt(cell) is EnemyProgress enemy)
                HurtEnemy(enemy, ExpeditionDamage.Resolve(damage, EnemyDefense(enemy), multiplier: multiplier), multiplier, source);
        }

        private float ChainMultiplier(int depth)
        {
            float bonus = Tuned ? CharmStrength(CharmEffect.ChainIncrease) : State.loadout?.charm?.ChainBonus ?? 0f;
            return Mathf.Min(ChainLimit, 1f + depth * (LinkIncrease + bonus));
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
                MoveEnemyAndReact(enemy, target, depth);
            }
        }

        private void MoveEnemyAndReact(EnemyProgress enemy, Vector2Int target, int depth)
        {
            Vector2Int prior = enemy.position;
            enemy.position = target;
            React(target, depth);
            if (enemy.kind != EnemyKind.TestRobot || Mechanisms == null)
                return;

            for (int y = 0; y < 2 && enemy.health > 0 && State.health > 0; y++)
            {
                for (int x = 0; x < 2 && enemy.health > 0 && State.health > 0; x++)
                {
                    var cell = target + new Vector2Int(x, y);
                    Vector2Int relative = cell - prior;
                    if (cell != target && (relative.x is < 0 or > 1 || relative.y is < 0 or > 1))
                        React(cell, depth);
                }
            }
        }
    }
}
