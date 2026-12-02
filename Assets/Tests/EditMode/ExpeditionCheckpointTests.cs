using System;
using System.IO;
using Dandelion.Expedition;
using NUnit.Framework;
using UnityEngine;

namespace Dandelion.Tests
{
    public sealed class ExpeditionCheckpointTests
    {
        private string path;
        private ExpeditionCheckpoint checkpoint;

        [SetUp]
        public void IsolateProfile()
        {
            path = Path.Combine(Application.temporaryCachePath, $"dandelion-qa-{Guid.NewGuid():N}");
            checkpoint = new ExpeditionCheckpoint(path);
        }

        [TearDown]
        public void RemoveFixture()
        {
            if (!Directory.Exists(path))
                return;
            foreach (string file in Directory.EnumerateFiles(path))
                File.Delete(file);
            Directory.Delete(path);
        }

        [Test]
        public void ResumePreservesFloorTurnWarningAndNextRoll()
        {
            ExpeditionState source = State(7);
            source.floor = 1;
            source.player = new Vector2Int(9, 4);
            var charger = source.floors[1].enemies[0];
            charger.warningOrigin = charger.position;
            charger.warning.Add(new Vector2Int(8, 4));
            charger.warning.Add(source.player);
            source.Roll(100);
            Assert.That(checkpoint.Save(source), Is.True);
            int upcomingRoll = source.Roll(100);

            Assert.That(checkpoint.Read(out ExpeditionState loaded), Is.EqualTo(CheckpointStatus.Ready));
            Assert.That(loaded.turn, Is.EqualTo(7));
            Assert.That(loaded.floor, Is.EqualTo(1));
            Assert.That(loaded.player, Is.EqualTo(source.player));
            Assert.That(loaded.floors[1].enemies[0].warning, Is.EqualTo(charger.warning));
            Assert.That(loaded.floors[1].enemies[0].warningOrigin, Is.EqualTo(charger.warningOrigin));
            Assert.That(loaded.Roll(100), Is.EqualTo(upcomingRoll));
        }

        [Test]
        public void ResumePreservesBothActorsStatusStrengthAndRemainingOpportunities()
        {
            ExpeditionState source = State(7);
            source.statuses.Add(new ExpeditionStatus { kind = StatusKind.AttackUp, strength = 3, remaining = 2 });
            source.floors[1].enemies[0].statuses.Add(new ExpeditionStatus { kind = StatusKind.Paralysis, strength = 100, remaining = 1 });

            Assert.That(checkpoint.Save(source), Is.True);
            Assert.That(checkpoint.Read(out ExpeditionState loaded), Is.EqualTo(CheckpointStatus.Ready));
            Assert.That(loaded.Attack, Is.EqualTo(5));
            Assert.That(loaded.statuses[0].remaining, Is.EqualTo(2));
            ExpeditionStatus enemyStatus = loaded.floors[1].enemies[0].statuses[0];
            Assert.That(enemyStatus.kind, Is.EqualTo(StatusKind.Paralysis));
            Assert.That(enemyStatus.strength, Is.EqualTo(100));
            Assert.That(enemyStatus.remaining, Is.EqualTo(1));
        }

        [Test]
        public void CheckpointRejectsDuplicateStatuses()
        {
            ExpeditionState source = State(7);
            source.statuses.Add(new ExpeditionStatus { kind = StatusKind.Poison, strength = 1, remaining = 2 });
            source.statuses.Add(new ExpeditionStatus { kind = StatusKind.Poison, strength = 2, remaining = 1 });

            Assert.That(checkpoint.Save(source), Is.False);
        }

        [Test]
        public void FailedWriteRetainsThePreviousCompleteTurnAndAllowsRetry()
        {
            Assert.That(checkpoint.Save(State(7)), Is.True);
            using (File.Open(Path.Combine(path, "expedition.lock"), FileMode.Open, FileAccess.Write, FileShare.None))
                Assert.That(checkpoint.Save(State(8)), Is.False);

            Assert.That(checkpoint.Read(out ExpeditionState beforeRetry), Is.EqualTo(CheckpointStatus.Ready));
            Assert.That(beforeRetry.turn, Is.EqualTo(7));
            Assert.That(checkpoint.Save(State(8)), Is.True);
            Assert.That(checkpoint.Read(out ExpeditionState afterRetry), Is.EqualTo(CheckpointStatus.Ready));
            Assert.That(afterRetry.turn, Is.EqualTo(8));
        }

        [TestCase("{")]
        [TestCase("{\"version\":41}")]
        public void ConfirmedRecoveryArchivesTheUnreadableVersion(string rejected)
        {
            Assert.That(checkpoint.Save(State(7)), Is.True);
            Assert.That(checkpoint.Save(State(8)), Is.True);
            string current = Path.Combine(path, "expedition.json");
            File.WriteAllText(current, rejected);

            Assert.That(checkpoint.Read(out _), Is.Not.EqualTo(CheckpointStatus.Ready));
            Assert.That(File.ReadAllText(current), Is.EqualTo(rejected));
            Assert.That(checkpoint.ReadPrevious(out ExpeditionState previous), Is.EqualTo(CheckpointStatus.Ready));
            Assert.That(previous.turn, Is.EqualTo(7));
            Assert.That(checkpoint.RestorePrevious(out ExpeditionState restored), Is.True);
            Assert.That(restored.turn, Is.EqualTo(7));
            string archive = Directory.GetFiles(path, "expedition.rejected-*.json")[0];
            Assert.That(File.ReadAllText(archive), Is.EqualTo(rejected));
        }

        [TestCase(1)]
        [TestCase(2)]
        public void LegacySaveMigratesWithoutChangingTheRandomState(int version)
        {
            Directory.CreateDirectory(path);
            ExpeditionState old = State(19);
            old.version = version;
            string content = JsonUtility.ToJson(old);
            if (version == 1)
                content = content.Replace(",\"bossToolTaken\":false", "");
            string current = Path.Combine(path, "expedition.json");
            File.WriteAllText(current, content);

            Assert.That(checkpoint.Read(out ExpeditionState loaded), Is.EqualTo(CheckpointStatus.Ready));
            Assert.That(loaded.version, Is.EqualTo(ExpeditionState.CurrentVersion));
            Assert.That(loaded.turn, Is.EqualTo(19));
            Assert.That(loaded.randomState, Is.EqualTo(old.randomState));
            Assert.That(loaded.bossToolTaken, Is.False);
            Assert.That(File.ReadAllText(current), Is.EqualTo(content));
        }

        [Test]
        public void RobotFootprintBlocksNarrowPassagesAndRequiresHeavyPush()
        {
            var robot = new EnemyProgress { kind = EnemyKind.TestRobot, position = new Vector2Int(4, 4), health = 6 };
            Assert.That(EnemyFootprint.Hit(robot, new[] { new Vector2Int(4, 4), new Vector2Int(5, 5) }), Is.True);
            Assert.That(EnemyFootprint.TryPush(robot, Vector2Int.right, false, _ => false), Is.False);
            Assert.That(EnemyFootprint.TryPush(robot, Vector2Int.right, true, cell => cell == new Vector2Int(6, 5)), Is.False);
            Assert.That(robot.position, Is.EqualTo(new Vector2Int(4, 4)));
            Assert.That(EnemyFootprint.TryPush(robot, Vector2Int.right, true, _ => false), Is.True);
            Assert.That(robot.position, Is.EqualTo(new Vector2Int(5, 4)));
        }

        private static ExpeditionState State(int turn) => new()
        {
            seed = 1749,
            randomState = 1749,
            turn = turn,
            floors = new()
            {
                new FloorProgress(),
                new FloorProgress
                {
                    enemies = new() { new EnemyProgress { kind = EnemyKind.PalletTug, health = 6, position = new Vector2Int(7, 4) } }
                }
            }
        };
    }
}
