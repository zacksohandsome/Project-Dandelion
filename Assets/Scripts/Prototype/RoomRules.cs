using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Prototype
{
    public enum RoomAction { Move, Wait, Attack, PickUp, PlaceTrap }
    public enum RoomResult { Exploring, Escaped, Defeated }
    public enum RoomCue { Move, Attack, Warning, Dash, Box, Switch, Plate, Trap, Damage, PickUp, Exit, BarrierBroken }

    public sealed class RoomRules
    {
        private readonly Func<Vector2Int, bool> blocked;
        private readonly AttackPattern attackPattern;
        private readonly Vector2Int exit;
        private readonly Vector2Int floorSwitch;
        private readonly Vector2Int plate;
        private readonly Vector2Int pickup;
        private readonly List<Vector2Int> warning = new();
        private Vector2Int? barrier;
        private Vector2Int? lastSeen;

        public RoomRules(Func<Vector2Int, bool> blocked, AttackPattern attackPattern, Vector2Int player,
            Vector2Int cart, Vector2Int box, Vector2Int floorSwitch, Vector2Int plate, Vector2Int pickup, Vector2Int exit,
            Vector2Int? barrier = null)
        {
            this.blocked = blocked;
            this.attackPattern = attackPattern;
            this.floorSwitch = floorSwitch;
            this.plate = plate;
            this.pickup = pickup;
            this.barrier = barrier;
            this.exit = exit;
            Player = player;
            Cart = cart;
            Box = box;
        }

        public Vector2Int Player { get; private set; }
        public Vector2Int Cart { get; private set; }
        public Vector2Int Box { get; private set; }
        public int PlayerHealth { get; private set; } = 10;
        public int CartHealth { get; private set; } = 6;
        public int Turn { get; private set; }
        public bool HasPickup { get; private set; } = true;
        public bool HasTrap { get; private set; }
        public bool SwitchPressed { get; private set; }
        public bool BarrierIntact => barrier.HasValue;
        public Vector2Int? Trap { get; private set; }
        public RoomResult Result { get; private set; }
        public IReadOnlyList<Vector2Int> Warning => warning;
        public event Action<RoomCue, Vector2Int, string> Cue;

        public IEnumerable<Vector2Int> AttackCells(Vector2Int direction)
        {
            foreach (Vector2Int offset in attackPattern.Offsets(direction))
            {
                Vector2Int target = Player + offset;
                if (ClearLine(Player, target))
                    yield return target;
            }
        }

        public bool Act(RoomAction action, Vector2Int direction = default)
        {
            if (Result != RoomResult.Exploring)
                return false;

            bool adjacent = direction != Vector2Int.zero && Mathf.Abs(direction.x) <= 1 && Mathf.Abs(direction.y) <= 1;
            bool spent = action switch
            {
                RoomAction.Move => adjacent && MovePlayer(direction),
                RoomAction.Wait => true,
                RoomAction.Attack => adjacent && Attack(direction),
                RoomAction.PickUp => PickUp(),
                RoomAction.PlaceTrap => adjacent && PlaceTrap(Player + direction),
                _ => false
            };

            if (!spent)
                return false;

            Turn++;
            if (PlayerHealth > 0 && Player == exit)
            {
                Result = RoomResult.Escaped;
                Emit(RoomCue.Exit, Player, "Evacuated");
                return true;
            }

            if (PlayerHealth > 0 && CartHealth > 0)
                MoveCart();

            if (PlayerHealth == 0)
                Result = RoomResult.Defeated;

            return true;
        }

        private bool MovePlayer(Vector2Int direction)
        {
            Vector2Int target = Player + direction;
            if (!CanStep(Player, target))
                return false;
            if (CartHealth > 0 && target == Cart)
                return Attack(direction);

            bool pushed = target == Box;
            if (pushed && !PushBox(direction))
                return false;

            Player = target;
            Emit(RoomCue.Move, Player);
            React(Player, pushed);
            return true;
        }

        private bool Attack(Vector2Int direction)
        {
            Emit(RoomCue.Attack, Player + direction);
            foreach (Vector2Int cell in AttackCells(direction))
            {
                if (CartHealth > 0 && cell == Cart)
                    Damage(cell, 2, "Basic attack");
            }
            return true;
        }

        private bool PickUp()
        {
            if (!HasPickup || Player != pickup)
                return false;
            HasPickup = false;
            HasTrap = true;
            Emit(RoomCue.PickUp, Player, "Trap picked up");
            return true;
        }

        private bool PlaceTrap(Vector2Int target)
        {
            if (!HasTrap || !CanStep(Player, target) || target == Box || target == Trap ||
                (HasPickup && target == pickup) || (CartHealth > 0 && target == Cart))
                return false;
            HasTrap = false;
            Trap = target;
            Emit(RoomCue.Trap, target, "Trap placed");
            return true;
        }

        private bool PushBox(Vector2Int direction)
        {
            Vector2Int target = Box + direction;
            if (!CanStep(Box, target) || target == Player || (CartHealth > 0 && target == Cart))
                return false;
            Box = target;
            Emit(RoomCue.Box, Box, "Box moved");
            return true;
        }

        private void MoveCart()
        {
            if (warning.Count > 0)
            {
                Dash();
                return;
            }

            Vector2Int delta = Player - Cart;
            int distance = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y));
            if (distance <= 6 && ClearLine(Cart, Player))
            {
                lastSeen = Player;
                if (delta.x == 0 || delta.y == 0)
                {
                    Vector2Int direction = Direction(delta);
                    for (int step = 1; step <= 6 && !Blocks(Cart + direction * step); step++)
                        warning.Add(Cart + direction * step);
                    Emit(RoomCue.Warning, Cart, "Cart is winding up");
                    return;
                }
            }

            if (!lastSeen.HasValue || lastSeen.Value == Cart)
                return;

            Vector2Int offset = Direction(lastSeen.Value - Cart);
            Vector2Int target = Cart + offset;
            if (!CanChase(target))
                target = Cart + new Vector2Int(offset.x, 0);
            if (!CanChase(target))
                target = Cart + new Vector2Int(0, offset.y);
            if (!CanChase(target))
                return;

            Cart = target;
            Emit(RoomCue.Move, Cart);
            React(Cart, false);
        }

        private bool CanChase(Vector2Int target) => target != Cart && target != Box && target != Player && CanStep(Cart, target);

        private void Dash()
        {
            Vector2Int[] path = warning.ToArray();
            warning.Clear();
            Vector2Int direction = path[0] - Cart;
            foreach (Vector2Int target in path)
            {
                if (target == Player)
                {
                    Damage(Player, 3, "Cart charge");
                    return;
                }

                bool pushed = target == Box;
                if (pushed && !PushBox(direction))
                    return;
                Cart = target;
                Emit(RoomCue.Dash, Cart);
                React(Cart, pushed);
                if (pushed || CartHealth == 0 || PlayerHealth == 0)
                    return;
            }
        }

        private void React(Vector2Int entered, bool pushedBox)
        {
            bool wasPressed = SwitchPressed;
            bool boxOnSwitch = Box == floorSwitch;
            SwitchPressed = boxOnSwitch || Player == floorSwitch || (CartHealth > 0 && Cart == floorSwitch);
            if (SwitchPressed && !wasPressed)
            {
                Emit(RoomCue.Switch, floorSwitch, "Floor switch pressed");
                Emit(RoomCue.Plate, plate, "Press dropped");
                Damage(plate, pushedBox && boxOnSwitch ? 5 : 3, "Drop plate");
                if (barrier == plate)
                {
                    barrier = null;
                    Emit(RoomCue.BarrierBroken, plate, "The drop plate broke the barrier");
                }
            }
            else if (wasPressed && !SwitchPressed)
            {
                Emit(RoomCue.Switch, floorSwitch);
            }

            if (Trap == entered)
            {
                Trap = null;
                Emit(RoomCue.Trap, entered, "Trap triggered");
                Damage(entered, 2, "Trap");
            }
        }

        private void Damage(Vector2Int target, int amount, string source)
        {
            if (target == Player)
                PlayerHealth = Mathf.Max(0, PlayerHealth - amount);
            else if (target == Cart && CartHealth > 0)
            {
                CartHealth = Mathf.Max(0, CartHealth - amount);
                if (CartHealth == 0)
                {
                    warning.Clear();
                    if (Cart == floorSwitch)
                        SwitchPressed = false;
                }
            }
            else
                return;

            Emit(RoomCue.Damage, target, $"{source} → {(target == Player ? "you" : "cart")} −{amount} HP");
        }

        private bool CanStep(Vector2Int from, Vector2Int to)
        {
            Vector2Int delta = to - from;
            return !Blocks(to) && (delta.x == 0 || delta.y == 0 ||
                !Blocks(from + new Vector2Int(delta.x, 0)) || !Blocks(from + new Vector2Int(0, delta.y)));
        }

        private bool Blocks(Vector2Int cell) => barrier == cell || blocked(cell);

        private bool ClearLine(Vector2Int from, Vector2Int to)
        {
            Vector2Int delta = to - from;
            int steps = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y));
            for (int step = 1; step <= steps; step++)
            {
                Vector2Int next = from + Vector2Int.RoundToInt((Vector2)delta * step / steps);
                Vector2Int previous = from + Vector2Int.RoundToInt((Vector2)delta * (step - 1) / steps);
                if (!CanStep(previous, next))
                    return false;
            }
            return true;
        }

        private static Vector2Int Direction(Vector2Int delta) => new(Math.Sign(delta.x), Math.Sign(delta.y));

        private void Emit(RoomCue cue, Vector2Int cell, string message = "") => Cue?.Invoke(cue, cell, message);
    }
}
