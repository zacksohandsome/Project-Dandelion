using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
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
        public void FieldActionButtonsStayVisibleWhileAMoveSaves()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/ExpeditionTrial.unity");
            try
            {
                ExpeditionController controller = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<ExpeditionController>(true)).Single();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                Type type = typeof(ExpeditionController);
                var boards = (ExpeditionBoard[])type.GetField("boards", flags).GetValue(controller);
                var attack = (AttackPattern)type.GetField("attack", flags).GetValue(controller);
                foreach (ExpeditionBoard board in boards)
                    board.RememberSpawnCells();
                var turns = new ExpeditionTurns(boards, attack, 0);
                turns.Start(0, ExpeditionDifficulty.Standard, 1749);
                type.GetField("turns", flags).SetValue(controller, turns);
                var buttons = (Component[])type.GetField("fieldButtons", flags).GetValue(controller);
                var primaryActions = new[] { buttons[1], buttons[2], buttons[4] };
                MethodInfo refresh = type.GetMethod("RefreshMouseControls", flags);
                PropertyInfo ready = type.GetProperty("FieldReady", flags);

                refresh.Invoke(controller, null);
                Assert.That(primaryActions.All(button => button.gameObject.activeSelf), Is.True);

                var save = new TaskCompletionSource<bool>();
                type.GetField("pendingSave", flags).SetValue(controller, true);
                type.GetField("savingTurn", flags).SetValue(controller, save.Task);
                refresh.Invoke(controller, null);
                Assert.That(primaryActions.All(button => button.gameObject.activeSelf), Is.True);
                Assert.That(ready.GetValue(controller), Is.False);

                save.SetResult(true);
                type.GetField("savingTurn", flags).SetValue(controller, null);
                type.GetField("pendingSave", flags).SetValue(controller, false);
                type.GetField("feedbackBoard", flags).SetValue(controller, turns.Board);
                refresh.Invoke(controller, null);
                Assert.That(primaryActions.All(button => button.gameObject.activeSelf), Is.True);
                Assert.That(ready.GetValue(controller), Is.False);

                type.GetField("feedbackBoard", flags).SetValue(controller, null);
                refresh.Invoke(controller, null);
                Assert.That(ready.GetValue(controller), Is.True);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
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

        [TestCase("empty")]
        [TestCase("merge")]
        [TestCase("swap")]
        [TestCase("blocked")]
        [TestCase("retained")]
        public void FieldPocketTransferKeepsItemsAndSavesOnlySuccessfulTurns(string scenario)
        {
            CargoKind incoming = CargoKind.RecoveryPotion;
            CargoKind outgoing = CargoKind.DullingPowder;
            int incomingLimit = ItemCatalog.Current.StackLimit(incoming);
            int outgoingLimit = ItemCatalog.Current.StackLimit(outgoing);
            var loadout = new ExpeditionLoadout { supplyPocketUnlocked = true, retainUnlocked = true };
            loadout.pack.Add(new CargoStack { kind = incoming, quantity = 2 });
            if (scenario == "merge")
                loadout.supplyPocket = new CargoStack { kind = incoming, quantity = incomingLimit - 1 };
            if (scenario is "swap" or "blocked")
            {
                int amount = scenario == "blocked" ? outgoingLimit + 1 : outgoingLimit;
                loadout.supplyPocket = new CargoStack { kind = outgoing, quantity = amount };
                while (loadout.pack.Count < loadout.capacity)
                    loadout.pack.Add(new CargoStack { kind = CargoKind.Parts, quantity = 1 });
            }
            if (scenario == "retained")
                loadout.retained = new CargoStack { kind = CargoKind.Parts, quantity = 1 };

            WithExpedition(loadout, turns =>
            {
                bool changed = scenario == "retained"
                    ? turns.RearrangeGear(3, retain: true)
                    : turns.TransferToSupplyPocket(0);
                Assert.That(changed, Is.EqualTo(scenario != "blocked"));
                Assert.That(turns.State.turn, Is.EqualTo(changed ? 1 : 0));
                switch (scenario)
                {
                    case "empty":
                        Assert.That(loadout.supplyPocket.quantity, Is.EqualTo(2));
                        Assert.That(loadout.pack, Is.Empty);
                        break;
                    case "merge":
                        Assert.That(loadout.supplyPocket.quantity, Is.EqualTo(incomingLimit));
                        Assert.That(loadout.pack.Single().quantity, Is.EqualTo(1));
                        break;
                    case "swap":
                        Assert.That(loadout.supplyPocket.kind, Is.EqualTo(incoming));
                        Assert.That(loadout.pack[0].kind, Is.EqualTo(outgoing));
                        Assert.That(loadout.pack[0].quantity, Is.EqualTo(outgoingLimit));
                        Assert.That(loadout.pack.Count, Is.EqualTo(loadout.capacity));
                        break;
                    case "blocked":
                        Assert.That(loadout.supplyPocket.kind, Is.EqualTo(outgoing));
                        Assert.That(loadout.supplyPocket.quantity, Is.EqualTo(outgoingLimit + 1));
                        Assert.That(loadout.pack[0].kind, Is.EqualTo(incoming));
                        break;
                    case "retained":
                        Assert.That(loadout.retained.kind, Is.EqualTo(incoming));
                        Assert.That(loadout.pack[0].kind, Is.EqualTo(CargoKind.Parts));
                        break;
                }
                if (changed)
                {
                    string expected = JsonUtility.ToJson(loadout);
                    Assert.That(checkpoint.Save(turns.State), Is.True);
                    Assert.That(checkpoint.Read(out ExpeditionState saved), Is.EqualTo(CheckpointStatus.Ready));
                    Assert.That(turns.TryRestore(saved), Is.True);
                    Assert.That(JsonUtility.ToJson(turns.State.loadout), Is.EqualTo(expected));
                }
            });
        }

        [Test]
        public void EveryCatalogItemHasAnIconReference()
        {
            ItemCatalog catalog = ItemCatalog.Current;
            Sprite[] gear = Enum.GetValues(typeof(GearKind)).Cast<GearKind>().Select(catalog.Icon).ToArray();
            Sprite[] cargo = Enum.GetValues(typeof(CargoKind)).Cast<CargoKind>().Where(kind => kind != CargoKind.Gear)
                .Select(catalog.Icon).ToArray();
            Sprite[] formulas = Enum.GetValues(typeof(ResearchFormula)).Cast<ResearchFormula>().Select(catalog.Icon).ToArray();
            Assert.That(gear.Length, Is.EqualTo(25));
            Assert.That(cargo.Length, Is.EqualTo(26));
            Assert.That(formulas.Length, Is.EqualTo(9));
            Assert.That(gear.Concat(cargo).Concat(formulas), Is.All.Not.Null);
            Assert.That(catalog.Icon(CargoKind.RobotControlRelay).name, Is.EqualTo("RobotControlRelay"));
            Assert.That(catalog.Icon(CargoKind.PalletDrivePin).name, Is.EqualTo("PalletDrivePin"));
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
