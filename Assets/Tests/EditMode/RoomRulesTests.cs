using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using NUnit.Framework;
using UnityEngine;

namespace Dandelion.Tests
{
    public sealed class RoomRulesTests
    {
        private AttackPattern pattern;

        [SetUp]
        public void CreatePattern() => pattern = ScriptableObject.CreateInstance<AttackPattern>();

        [TearDown]
        public void DestroyPattern() => Object.DestroyImmediate(pattern);

        [Test]
        public void CartWarnsBeforePushingBoxAndTriggeringPlate()
        {
            RoomRules room = Start();
            Assert.That(room.Act(RoomAction.Wait), Is.True);
            Assert.That(room.Warning, Does.Contain(room.Player));
            Assert.That(room.Cart, Is.EqualTo(new Vector2Int(6, 3)));

            var cues = new List<RoomCue>();
            room.Cue += (cue, _, _) => cues.Add(cue);
            Assert.That(room.Act(RoomAction.Wait), Is.True);
            Assert.That(room.Box, Is.EqualTo(new Vector2Int(4, 3)));
            Assert.That(room.CartHealth, Is.EqualTo(1));
            Assert.That(cues, Is.EqualTo(new[] { RoomCue.Box, RoomCue.Dash, RoomCue.Switch, RoomCue.Plate, RoomCue.Damage }));
        }

        [Test]
        public void BlockedPushDoesNotSpendATurn()
        {
            RoomRules room = Start();
            Move(room, 1, 0);
            Move(room, 1, 0);

            Assert.That(room.Act(RoomAction.Move, Vector2Int.right), Is.False);
            Assert.That(room.Turn, Is.EqualTo(2));
            Assert.That(room.Player, Is.EqualTo(new Vector2Int(3, 3)));
            Assert.That(room.Box, Is.EqualTo(new Vector2Int(4, 3)));
        }

        [Test]
        public void PushingBoxOntoSwitchCanHurtPlayer()
        {
            RoomRules room = Start();
            Move(room, 0, -1);
            Move(room, 1, 0);
            Move(room, 1, 0);
            Move(room, 1, 1);

            bool selfDamage = false;
            room.Cue += (cue, cell, message) => selfDamage |= cue == RoomCue.Damage && cell == room.Player && message.StartsWith("Drop plate", System.StringComparison.Ordinal);
            Move(room, 1, 0);
            Assert.That(selfDamage, Is.True);
        }

        [Test]
        public void OnlyTheDropPlateOpensTheTrainingBarrier()
        {
            var barrier = new Vector2Int(8, 3);
            var atGate = new RoomRules(Blocked, pattern, new(7, 3), new(6, 3), new(5, 3), new(4, 3), barrier,
                new(3, 1), new(10, 3), barrier);
            Assert.That(atGate.Act(RoomAction.Move, Vector2Int.right), Is.False);
            Assert.That(atGate.AttackCells(Vector2Int.right), Is.Empty);
            Assert.That(atGate.Act(RoomAction.Attack, Vector2Int.right), Is.True);
            Assert.That(atGate.BarrierIntact, Is.True);

            var training = new RoomRules(Blocked, pattern, new(1, 2), new(6, 3), new(5, 3), new(4, 3), barrier,
                new(3, 1), new(10, 3), barrier);
            Move(training, 0, 1);
            Assert.That(training.Warning, Does.Contain(training.Player));
            Assert.That(training.BarrierIntact, Is.True);
            Assert.That(training.Act(RoomAction.Wait), Is.True);
            Assert.That(training.BarrierIntact, Is.False);
            Assert.That(training.Box, Is.EqualTo(new Vector2Int(4, 3)));
        }

        [Test]
        public void TrapRequiresPickupAndDamagesTheFirstCharacterOnce()
        {
            RoomRules room = Start();
            Move(room, 1, -1);
            Move(room, 1, -1);
            Assert.That(room.HasPickup, Is.True);
            Assert.That(room.HasTrap, Is.False);
            Assert.That(room.Act(RoomAction.PickUp), Is.True);
            Assert.That(room.Act(RoomAction.PlaceTrap, Vector2Int.left), Is.True);
            int health = room.PlayerHealth;

            Move(room, -1, 0);

            Assert.That(room.PlayerHealth, Is.EqualTo(health - 2));
            Assert.That(room.Trap, Is.Null);
        }

        [Test]
        public void AttackUsesTheSameTerrainCheckedCellsAsThePreview()
        {
            RoomRules room = Start();
            Move(room, 1, -1);
            Move(room, 1, 0);
            Move(room, 1, 0);
            Assert.That(room.AttackCells(Vector2Int.right), Does.Contain(room.Cart));
            Assert.That(room.Act(RoomAction.Attack, Vector2Int.right), Is.True);
            Assert.That(room.CartHealth, Is.EqualTo(4));

            pattern.Toggle(false, new Vector2Int(0, 3));
            Assert.That(room.AttackCells(Vector2Int.up).Contains(room.Player + Vector2Int.up * 3), Is.False);
        }

        [TestCase(0, 1)]
        [TestCase(1, 1)]
        [TestCase(1, 0)]
        [TestCase(1, -1)]
        [TestCase(0, -1)]
        [TestCase(-1, -1)]
        [TestCase(-1, 0)]
        [TestCase(-1, 1)]
        public void BasicPatternFollowsEachDirection(int x, int y)
        {
            var direction = new Vector2Int(x, y);
            Assert.That(pattern.Offsets(direction).Single(), Is.EqualTo(direction));
        }

        private RoomRules Start() => new(Blocked, pattern, new(1, 3), new(6, 3), new(5, 3), new(4, 3), new(5, 3), new(3, 1), new(10, 3));

        private static bool Blocked(Vector2Int cell) => cell.x < 1 || cell.x > 11 || cell.y < 1 || cell.y > 7 ||
            (cell.y is >= 4 and <= 6 && cell.x is >= 4 and <= 8) || (cell.y <= 2 && cell.x == 6);

        private static void Move(RoomRules room, int x, int y) => Assert.That(room.Act(RoomAction.Move, new Vector2Int(x, y)), Is.True);
    }
}
