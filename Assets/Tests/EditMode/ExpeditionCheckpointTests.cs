using System;
using System.IO;
using System.Linq;
using Dandelion.Expedition;
using Dandelion.Prototype;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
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

        [TestCase(false)]
        [TestCase(true)]
        public void GroundPickupPacksAvailableCapacityAndResolvesReplacementInOneSavedTurn(bool replace)
        {
            var loadout = new ExpeditionLoadout { supplyPocketUnlocked = true, trapPocketUnlocked = true };
            CargoKind kind = CargoKind.RecoveryPotion;
            int limit = ItemCatalog.Current.StackLimit(kind);
            Assert.That(loadout.AddMaterial(kind, limit - 1), Is.True);
            for (int i = 0; i < loadout.capacity; i++)
                loadout.pack.Add(new CargoStack { kind = CargoKind.Parts, quantity = 3 });
            WithExpedition(loadout, turns =>
            {
                var offered = new GroundCargo
                {
                    cell = turns.State.player,
                    stack = new CargoStack { kind = kind, quantity = limit + 2 }
                };
                turns.Current.groundCargo.Add(offered);
                int index = turns.GroundLootAt(turns.State.player).ToList().FindIndex(offer => offer.Kind == ExpeditionInteraction.GroundCargo);
                bool picked = turns.Act(ExpeditionAction.Interact, interaction: ExpeditionInteraction.GroundCargo,
                    pickupIndex: index, replacement: replace ? (FieldCargoSlot.Backpack, 0) : null);

                Assert.That(picked, Is.True);
                Assert.That(turns.State.turn, Is.EqualTo(1));
                Assert.That(loadout.supplyPocket.quantity, Is.EqualTo(limit));
                Assert.That(loadout.trapPocket, Is.Null);
                Assert.That(offered.stack.quantity, Is.EqualTo(replace ? 1 : limit + 1));
                Assert.That(loadout.pack[0].kind, Is.EqualTo(replace ? kind : CargoKind.Parts));
                if (replace)
                {
                    Assert.That(loadout.pack[0].quantity, Is.EqualTo(limit));
                    Assert.That(turns.Current.groundCargo.Single(cargo => cargo.stack.kind == CargoKind.Parts).stack.quantity, Is.EqualTo(3));
                }
                Assert.That(checkpoint.Save(turns.State), Is.True);
                Assert.That(checkpoint.Read(out ExpeditionState saved), Is.EqualTo(CheckpointStatus.Ready));
                Assert.That(turns.TryRestore(saved), Is.True);
                Assert.That(turns.State.loadout.supplyPocket.quantity, Is.EqualTo(limit));
                Assert.That(turns.Current.groundCargo.Single(cargo => cargo.stack.kind == kind).stack.quantity,
                    Is.EqualTo(replace ? 1 : limit + 1));
            });
        }

        [Test]
        public void RecoveryPotionUsesCatalogAmountAndSavesActualHealthChange()
        {
            var loadout = new ExpeditionLoadout();
            Assert.That(loadout.AddMaterial(CargoKind.RecoveryPotion, 1), Is.True);
            WithExpedition(loadout, turns =>
            {
                turns.State.health = turns.State.HealthLimit - 2;
                Assert.That(ItemCatalog.Current.Effects(CargoKind.RecoveryPotion).Single().amount, Is.EqualTo(5));
                Assert.That(turns.Act(ExpeditionAction.UseRecoveryPotion), Is.True);
                Assert.That(turns.State.health, Is.EqualTo(turns.State.HealthLimit));
                Assert.That(checkpoint.Save(turns.State), Is.True);
                Assert.That(checkpoint.Read(out ExpeditionState saved), Is.EqualTo(CheckpointStatus.Ready));
                ExpeditionEvent recovery = saved.recentEvents.Single(entry => entry.phrase.kind == JournalPhraseKind.HealthRecovered);
                Assert.That(recovery.phrase.amount, Is.EqualTo(2));
                Assert.That(recovery.Description, Does.Contain("Restored 2 HP"));
            });
        }

        private static void WithExpedition(ExpeditionLoadout loadout, Action<ExpeditionTurns> check)
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/ExpeditionTrial.unity");
            try
            {
                ExpeditionController controller = scene.GetRootGameObjects().SelectMany(root =>
                    root.GetComponentsInChildren<ExpeditionController>(true)).Single();
                var fields = new SerializedObject(controller);
                SerializedProperty boardList = fields.FindProperty("boards");
                var boards = new ExpeditionBoard[boardList.arraySize];
                for (int i = 0; i < boards.Length; i++)
                {
                    boards[i] = (ExpeditionBoard)boardList.GetArrayElementAtIndex(i).objectReferenceValue;
                    boards[i].RememberSpawnCells();
                }
                var turns = new ExpeditionTurns(boards, (AttackPattern)fields.FindProperty("attack").objectReferenceValue, easyRecovery: 3);
                turns.Start(0, ExpeditionDifficulty.Standard, 1749, "m19-qa", loadout);
                foreach (EnemyProgress enemy in turns.Current.enemies)
                {
                    enemy.health = 0;
                    enemy.lootTaken = true;
                }
                check(turns);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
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
