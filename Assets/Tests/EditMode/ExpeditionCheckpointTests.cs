using System;
using System.Collections.Generic;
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
            Assert.That(cargo.Length, Is.EqualTo(32));
            Assert.That(formulas.Length, Is.EqualTo(9));
            Assert.That(gear.Concat(cargo).Concat(formulas), Is.All.Not.Null);
            Assert.That(catalog.Icon(CargoKind.RobotControlRelay).name, Is.EqualTo("RobotControlRelay"));
            Assert.That(catalog.Icon(CargoKind.PalletDrivePin).name, Is.EqualTo("PalletDrivePin"));
        }

        [TestCase(CargoKind.CounterfeitLifelineTea, CargoKind.LifelineTea)]
        [TestCase(CargoKind.CounterfeitLikeNewSpray, CargoKind.LikeNewSpray)]
        [TestCase(CargoKind.CounterfeitComplaintTape, CargoKind.ComplaintTape)]
        [TestCase(CargoKind.CounterfeitExitLamp, CargoKind.ExitLamp)]
        [TestCase(CargoKind.CounterfeitBloatedHerring, CargoKind.BloatedHerring)]
        [TestCase(CargoKind.CounterfeitSofteningPowder, CargoKind.SofteningPowder)]
        public void CounterfeitsUseGenuineTargetingWithDistinctIconsAndEffects(CargoKind counterfeit, CargoKind original)
        {
            ItemCatalog catalog = ItemCatalog.Current;
            ExpeditionAction fakeAction = FieldConsumable.Action(counterfeit).Value;
            Assert.That(FieldConsumable.Cargo(fakeAction), Is.EqualTo(counterfeit));
            Assert.That(CargoStack.ApparentKind(counterfeit), Is.EqualTo(original));
            Assert.That(catalog.Icon(counterfeit), Is.Not.SameAs(catalog.Icon(original)));
            Assert.That(catalog.ThrowRange(counterfeit), Is.EqualTo(catalog.ThrowRange(original)));
            Assert.That(catalog.RequiresEmptyTarget(counterfeit), Is.EqualTo(catalog.RequiresEmptyTarget(original)));
            Assert.That(ItemEffectText.Describe(catalog.Effects(counterfeit)),
                Is.Not.EqualTo(ItemEffectText.Describe(catalog.Effects(original))));
        }

        [Test]
        public void CounterfeitTeaHealsOnceAndCounterfeitSprayRemovesBothStatusKinds()
        {
            var loadout = new ExpeditionLoadout();
            Assert.That(loadout.AddMaterial(CargoKind.CounterfeitLifelineTea, 1), Is.True);
            Assert.That(loadout.AddMaterial(CargoKind.CounterfeitLikeNewSpray, 1), Is.True);
            WithExpedition(loadout, turns =>
            {
                turns.State.health = 5;
                Assert.That(turns.Act(FieldConsumable.Action(CargoKind.CounterfeitLifelineTea).Value), Is.True);
                Assert.That(turns.State.health, Is.EqualTo(6));
                Assert.That(turns.Act(ExpeditionAction.Wait), Is.True);
                Assert.That(turns.State.health, Is.EqualTo(6));
                turns.State.statuses.Add(new ExpeditionStatus { kind = StatusKind.AttackUp, strength = 2, remaining = 4 });
                turns.State.statuses.Add(new ExpeditionStatus { kind = StatusKind.EvasionDown, strength = 20, remaining = 4 });
                turns.State.temporaryHealth = 2;
                turns.State.temporaryHealthUntil = turns.State.turn + 4;
                Assert.That(turns.Act(FieldConsumable.Action(CargoKind.CounterfeitLikeNewSpray).Value), Is.True);
                Assert.That(turns.State.statuses, Is.Empty);
                Assert.That(turns.State.temporaryHealth, Is.Zero);
                Assert.That(loadout.HasMaterial(CargoKind.CounterfeitLikeNewSpray), Is.False);
            });
        }

        [Test]
        public void CounterfeitThrowsApplyTheirOwnLandingEffects()
        {
            var loadout = new ExpeditionLoadout { weapon = new Gear { kind = GearKind.BasicTool } };
            foreach (CargoKind kind in new[]
            {
                CargoKind.CounterfeitRecoveryPotion, CargoKind.CounterfeitComplaintTape,
                CargoKind.CounterfeitBloatedHerring, CargoKind.CounterfeitSofteningPowder
            })
                Assert.That(loadout.AddMaterial(kind, 1), Is.True);

            WithGeneratedExpedition(CargoDistrict.AnomalyArchive, loadout, turns =>
            {
                EnemyProgress investigator = turns.Current.enemies.First();
                foreach (EnemyProgress enemy in turns.Current.enemies.Where(enemy => enemy != investigator))
                    enemy.health = 0;
                // 固定靶子的行動時點，驗證落地結算本身，避免同一回合的敵人移動干擾下一次投擲。
                investigator.room = 0;
                turns.State.health = 6;
                Assert.That(turns.Act(ExpeditionAction.UseCounterfeitPotion), Is.True);
                Assert.That(turns.State.health, Is.EqualTo(3));

                investigator.investigateUntil = turns.State.turn + 4;
                Vector2Int[] walkable = turns.State.generatedLayout[0].walkable;
                Vector2Int tapeTarget = walkable.First(cell => turns.CanUseConsumable(CargoKind.CounterfeitComplaintTape, cell));
                Assert.That(turns.Act(FieldConsumable.Action(CargoKind.CounterfeitComplaintTape).Value,
                    tapeTarget - turns.State.player), Is.True);
                Assert.That(investigator.investigateUntil, Is.Zero);
                Assert.That(turns.TakeFeedback().Any(entry => entry.cell == tapeTarget &&
                    entry.phrase.kind == JournalPhraseKind.ComplaintTapeLine && entry.phrase.amount is >= 3 and < 6), Is.True);

                Vector2Int enemyCell = walkable.First(cell => turns.CanUseConsumable(CargoKind.CounterfeitBloatedHerring, cell));
                investigator.position = enemyCell;
                investigator.health = investigator.HealthLimit;
                int before = investigator.health;
                Assert.That(turns.Act(FieldConsumable.Action(CargoKind.CounterfeitBloatedHerring).Value,
                    enemyCell - turns.State.player), Is.True);
                Assert.That(investigator.health, Is.EqualTo(before - 1));
                Assert.That(investigator.statuses.Any(status => status.kind == StatusKind.EvasionDown), Is.True);

                Assert.That(turns.Act(FieldConsumable.Action(CargoKind.CounterfeitSofteningPowder).Value,
                    enemyCell - turns.State.player), Is.True);
                Assert.That(investigator.statuses.Any(status => status.kind == StatusKind.AttackUp), Is.True);
                Assert.That(investigator.statuses.Any(status => status.kind == StatusKind.AttackDown), Is.False);
            });
        }

        [TestCase(CargoKind.ComplaintTape, 0)]
        [TestCase(CargoKind.CounterfeitComplaintTape, 3)]
        public void ComplaintTapeShowsEachLineOncePerCycleAfterReload(CargoKind kind, int firstLine)
        {
            var loadout = new ExpeditionLoadout { weapon = new Gear { kind = GearKind.BasicTool } };
            Assert.That(loadout.AddMaterial(kind, 3), Is.True);
            WithGeneratedExpedition(CargoDistrict.AnomalyArchive, loadout, turns =>
            {
                foreach (EnemyProgress enemy in turns.Current.enemies)
                    enemy.health = 0;
                ExpeditionAction action = FieldConsumable.Action(kind).Value;
                Vector2Int target = turns.State.generatedLayout[0].walkable.First(cell => turns.CanUseConsumable(kind, cell));
                Assert.That(turns.Act(action), Is.False);
                var lines = new List<int>();
                int combatRoll = turns.State.randomState;
                for (int use = 0; use < 3; use++)
                {
                    Assert.That(turns.Act(action, target - turns.State.player), Is.True);
                    ExpeditionEvent subtitle = turns.TakeFeedback().Single(entry => entry.phrase.kind == JournalPhraseKind.ComplaintTapeLine);
                    Assert.That(subtitle.cell, Is.EqualTo(target));
                    Assert.That(subtitle.DisplayLabel, Is.Not.Empty);
                    lines.Add(subtitle.phrase.amount);
                    ExpeditionState saved = JsonUtility.FromJson<ExpeditionState>(JsonUtility.ToJson(turns.State));
                    Assert.That(turns.TryRestore(saved), Is.True);
                }
                Assert.That(lines, Is.EquivalentTo(Enumerable.Range(firstLine, 3)));
                Assert.That(turns.State.randomState, Is.EqualTo(combatRoll));
            });
        }

        [Test]
        public void MainlineBossesMeetTheirEffectiveHitBaselines()
        {
            ExpeditionTuning tuning = ItemCatalog.Current.Enemies;
            var starter = new ExpeditionLoadout { weapon = new Gear { kind = GearKind.BasicTool } };
            var coldChain = new ExpeditionLoadout
            {
                weapon = new Gear { kind = GearKind.ServiceTool },
                armor = new Gear { kind = GearKind.WorkVest },
                attackRank = 1,
                healthRank = 1
            };
            var archive = new ExpeditionLoadout
            {
                weapon = new Gear { kind = GearKind.SnowLeopardClaw },
                armor = new Gear { kind = GearKind.WorkVest },
                attackRank = 1,
                healthRank = 2,
                defenseRank = 1
            };
            int EffectiveHits(EnemyKind kind, ExpeditionLoadout loadout) => Mathf.CeilToInt(
                tuning.BaseEnemyHealth(kind) / (float)ExpeditionDamage.Resolve(loadout.Attack, tuning.BaseEnemyDefense(kind)));
            int PlayerDamage(ExpeditionLoadout loadout, int damage, bool environment = false) =>
                ExpeditionDamage.Resolve(damage, loadout.Defense, loadout.Mitigation(environment));

            Assert.That(EffectiveHits(EnemyKind.GiantShawarma, starter), Is.EqualTo(5));
            int shawarmaStrike = PlayerDamage(starter, tuning.StrikeDamage(EnemyKind.GiantShawarma));
            int shawarmaCharge = PlayerDamage(starter, tuning.field.shawarmaChargeDamage);
            Assert.That(shawarmaStrike + shawarmaCharge, Is.LessThan(starter.MaxHealth));
            Assert.That(2 * shawarmaStrike + shawarmaCharge, Is.GreaterThanOrEqualTo(starter.MaxHealth));
            Assert.That(EffectiveHits(EnemyKind.SortingMainframe, starter), Is.EqualTo(10));
            int mainframeStrike = PlayerDamage(starter, tuning.StrikeDamage(EnemyKind.SortingMainframe));
            Assert.That(mainframeStrike, Is.LessThan(starter.MaxHealth));
            Assert.That(2 * mainframeStrike, Is.GreaterThanOrEqualTo(starter.MaxHealth));
            Assert.That(EffectiveHits(EnemyKind.FreezerKing, coldChain), Is.InRange(10, 15));
            Assert.That(PlayerDamage(coldChain, tuning.field.freezerBreathDamage, environment: true), Is.LessThan(coldChain.MaxHealth));
            Assert.That(EffectiveHits(EnemyKind.SecondReturnCabinet, archive), Is.InRange(13, 18));
            Assert.That(tuning.field.cabinetBaitDamage, Is.LessThan(archive.MaxHealth));
        }

        [Test]
        public void ShawarmaStrikeLeavesAnOpportunityAfterCheckpointRestore()
        {
            var loadout = new ExpeditionLoadout { weapon = new Gear { kind = GearKind.BasicTool } };
            Assert.That(loadout.AddMaterial(CargoKind.RecoveryPotion, 1), Is.True);
            WithGeneratedExpedition(CargoDistrict.LiveHolding, loadout, turns =>
            {
                turns.State.floor = 1;
                EnemyProgress boss = turns.Current.enemies.Single(enemy => enemy.kind == EnemyKind.GiantShawarma);
                foreach (EnemyProgress enemy in turns.Current.enemies.Where(enemy => enemy != boss))
                    enemy.health = 0;
                Vector2Int playerCell = turns.State.generatedLayout[1].walkable.First(cell =>
                    cell != turns.Board.Exit && turns.Board.InBossArea(cell) && GridGeometry.Distance(cell, boss.position) == 1 &&
                    GridGeometry.ClearLine(boss.position, cell, turns.Board.Blocks));
                turns.State.player = playerCell;
                turns.Current.enteredBossArea = true;
                turns.Current.discoveredRooms |= turns.Board.DiscoveryMask(playerCell);

                Assert.That(turns.Act(ExpeditionAction.Wait), Is.True);
                Assert.That(turns.State.health, Is.EqualTo(7));
                Assert.That(turns.TakeFeedback().Any(entry => entry.cue == RoomCue.Attack && entry.cell == playerCell), Is.True);
                ExpeditionState saved = JsonUtility.FromJson<ExpeditionState>(JsonUtility.ToJson(turns.State));
                Assert.That(turns.TryRestore(saved), Is.True);
                Assert.That(turns.Act(ExpeditionAction.UseRecoveryPotion), Is.True);
                Assert.That(turns.State.health, Is.EqualTo(10));
                Assert.That(turns.TakeFeedback().Any(entry => entry.cue == RoomCue.Attack), Is.False);
            });
        }

        [Test]
        public void FalseExitMarksAnotherRoomAndClearsOnArrivalAfterReload()
        {
            var loadout = new ExpeditionLoadout { weapon = new Gear { kind = GearKind.BasicTool } };
            Assert.That(loadout.AddMaterial(CargoKind.CounterfeitExitLamp, 1), Is.True);
            WithGeneratedExpedition(CargoDistrict.AnomalyArchive, loadout, turns =>
            {
                int startRoom = turns.Board.DiscoveryMask(turns.State.player);
                Assert.That(turns.Act(FieldConsumable.Action(CargoKind.CounterfeitExitLamp).Value), Is.True);
                int markedRoom = turns.Current.falseExitRoom;
                Assert.That(markedRoom, Is.Not.Zero.And.Not.EqualTo(startRoom).And.Not.EqualTo(turns.Board.DiscoveryMask(turns.Board.Exit)));
                ExpeditionState saved = JsonUtility.FromJson<ExpeditionState>(JsonUtility.ToJson(turns.State));
                Assert.That(turns.TryRestore(saved), Is.True);
                Assert.That(turns.Current.falseExitRoom, Is.EqualTo(markedRoom));
                foreach (EnemyProgress enemy in turns.Current.enemies)
                    enemy.health = 0;
                Vector2Int[] ground = turns.State.generatedLayout[0].walkable;
                Vector2Int step = ground.First(cell => turns.Board.DiscoveryMask(cell) == markedRoom &&
                    ground.Any(previous => GridGeometry.Distance(previous, cell) == 1 &&
                        turns.Board.DiscoveryMask(previous) != markedRoom && GridGeometry.CanStep(previous, cell, turns.Board.Blocks)));
                Vector2Int origin = ground.First(cell => GridGeometry.Distance(cell, step) == 1 &&
                    turns.Board.DiscoveryMask(cell) != markedRoom && GridGeometry.CanStep(cell, step, turns.Board.Blocks));
                turns.State.player = origin;
                Assert.That(turns.Act(ExpeditionAction.Move, step - origin), Is.True);
                Assert.That(turns.Current.falseExitRoom, Is.Zero);
                Assert.That(turns.Current.exitRoomRevealed, Is.False);
                Assert.That(turns.TakeFeedback().Any(entry => entry.DisplayLabel ==
                    GameText.Get("field.falseExitCleared", "There is no exit here.")), Is.True);
            });
        }

        [Test]
        public void LiftAndEvacuationRequireExplicitInteraction()
        {
            var loadout = new ExpeditionLoadout { weapon = new Gear { kind = GearKind.BasicTool } };
            WithGeneratedExpedition(CargoDistrict.LiveHolding, loadout, turns =>
            {
                foreach (EnemyProgress enemy in turns.State.floors.SelectMany(floor => floor.enemies))
                    enemy.health = 0;
                for (int floor = 0; floor < turns.State.floors.Count; floor++)
                {
                    ExpeditionBoard board = turns.Board;
                    Vector2Int exit = board.Exit;
                    turns.State.player = turns.State.generatedLayout[floor].walkable.First(cell =>
                        GridGeometry.Distance(cell, exit) == 1 && GridGeometry.CanStep(cell, exit, board.Blocks));
                    Assert.That(turns.Act(ExpeditionAction.Move, exit - turns.State.player), Is.True);
                    Assert.That(turns.State.player, Is.EqualTo(exit));
                    Assert.That(turns.Act(ExpeditionAction.Wait), Is.True);
                    Assert.That(turns.Act(ExpeditionAction.Interact), Is.False);
                    Assert.That(turns.State.floor, Is.EqualTo(floor));
                    Assert.That(turns.State.result, Is.EqualTo(ExpeditionResult.Exploring));
                    Assert.That(turns.Act(ExpeditionAction.Interact, interaction: ExpeditionInteraction.Departure), Is.True);
                }
                Assert.That(turns.State.result, Is.EqualTo(ExpeditionResult.Evacuated));
            });
        }

        [TestCase("exit")]
        [TestCase("shop")]
        [TestCase("researcher")]
        public void DropsAndResumedCargoAvoidInteractionCells(string marker)
        {
            var loadout = new ExpeditionLoadout { weapon = new Gear { kind = GearKind.BasicTool } };
            WithGeneratedExpedition(CargoDistrict.LiveHolding, loadout, turns =>
            {
                ExpeditionBoard board = turns.Board;
                Vector2Int reserved = marker switch
                {
                    "shop" => board.Shop.Value,
                    "researcher" => board.Researcher.Value,
                    _ => board.Exit
                };
                EnemyProgress target = turns.Current.enemies.First(enemy => enemy.kind == EnemyKind.Chicken);
                foreach (EnemyProgress enemy in turns.Current.enemies.Where(enemy => enemy != target))
                    enemy.health = 0;
                Vector2Int originalPosition = target.position;
                target.position = reserved;
                int existingCargo = turns.Current.groundCargo.Count;
                typeof(ExpeditionTurns).GetMethod("HurtEnemy", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(turns, new object[] { target, target.health, 1f, "Test" });
                GroundCargo[] drops = turns.Current.groundCargo.Skip(existingCargo).ToArray();
                Assert.That(drops, Is.Not.Empty);
                Assert.That(drops.All(cargo => cargo.cell != reserved &&
                    GridGeometry.Distance(cargo.cell, reserved) <= 1), Is.True);

                turns.State.player = reserved;
                Assert.That(turns.DropCargo(FieldCargoSlot.Equipped, (int)GearSlot.Weapon), Is.True);
                Assert.That(turns.Current.groundCargo.Single(cargo => cargo.stack.gear?.kind == GearKind.BasicTool).cell,
                    Is.Not.EqualTo(reserved));

                target.position = originalPosition;
                ExpeditionState saved = JsonUtility.FromJson<ExpeditionState>(JsonUtility.ToJson(turns.State));
                saved.floors[saved.floor].groundCargo.Add(new GroundCargo
                {
                    cell = reserved,
                    stack = new CargoStack { kind = CargoKind.Parts, quantity = 21 }
                });
                Assert.That(turns.TryRestore(saved), Is.True);
                Assert.That(turns.Current.groundCargo.All(cargo => cargo.cell != reserved), Is.True);
                Assert.That(turns.Current.groundCargo.Any(cargo => cargo.stack.kind == CargoKind.Parts && cargo.stack.quantity == 21), Is.True);
            });
        }

        [Test]
        public void BossRewardAndMaterialsLandTogetherBesideTheExit()
        {
            var loadout = new ExpeditionLoadout { weapon = new Gear { kind = GearKind.BasicTool } };
            WithGeneratedExpedition(CargoDistrict.LiveHolding, loadout, turns =>
            {
                turns.State.floor = 1;
                Vector2Int exit = turns.Board.Exit;
                EnemyProgress boss = turns.Current.enemies.Single(enemy => enemy.kind == EnemyKind.GiantShawarma);
                foreach (EnemyProgress enemy in turns.Current.enemies.Where(enemy => enemy != boss))
                    enemy.health = 0;
                boss.position = exit;
                turns.State.player = turns.State.generatedLayout[1].walkable.First(cell =>
                    GridGeometry.Distance(cell, exit) == 1 && turns.Board.InBossArea(cell) &&
                    GridGeometry.CanStep(cell, exit, turns.Board.Blocks));
                turns.Current.enteredBossArea = true;
                typeof(ExpeditionTurns).GetMethod("HurtEnemy", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(turns, new object[] { boss, boss.health, 1f, "Test" });
                GroundCargo reward = turns.Current.groundCargo.Single(cargo => cargo.stack.gear?.kind == GearKind.SalvageTool);
                Assert.That(reward.cell, Is.Not.EqualTo(exit));
                Assert.That(GridGeometry.Distance(reward.cell, exit), Is.EqualTo(1));
                Assert.That(turns.Current.groundCargo.Any(cargo => cargo.cell == reward.cell && cargo.stack.kind == CargoKind.Specimen), Is.True);
                turns.State.player = reward.cell;
                var pickups = turns.GroundLootAt(reward.cell).ToArray();
                int index = Array.FindIndex(pickups, pickup => pickup.Item.type == ExpeditionItemType.Gear);
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                Assert.That(turns.Act(ExpeditionAction.Interact, interaction: ExpeditionInteraction.GroundCargo, pickupIndex: index), Is.True);
                Assert.That(turns.State.bossToolTaken, Is.True);
                Assert.That(turns.State.result, Is.EqualTo(ExpeditionResult.Exploring));
            });
        }

        private static void WithGeneratedExpedition(CargoDistrict district, ExpeditionLoadout loadout, Action<ExpeditionTurns> check)
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/ExpeditionTrial.unity");
            try
            {
                ExpeditionController controller = scene.GetRootGameObjects().SelectMany(root =>
                    root.GetComponentsInChildren<ExpeditionController>(true)).Single();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                T ReadField<T>(string name) => (T)typeof(ExpeditionController).GetField(name, flags).GetValue(controller);
                var boards = ReadField<ExpeditionBoard[]>("boards");
                var districtBoards = ReadField<ExpeditionBoard[]>("districtBoards");
                var variants = ReadField<ExpeditionBoard[]>("districtVariants");
                foreach (ExpeditionBoard board in boards.Concat(districtBoards).Concat(variants))
                    board.RememberSpawnCells();
                DistrictDefinition definition = DistrictDefinition.Load(district);
                Assert.That(DistrictLayout.TryGenerate(definition, 1749, out DistrictFloorLayout[] layout, out string error), Is.True, error);
                typeof(ExpeditionController).GetField("district", flags).SetValue(controller, district);
                typeof(ExpeditionController).GetMethod("InitialiseGeneratedBoards", flags).Invoke(controller, new object[] { layout });
                var turns = new ExpeditionTurns(boards, ReadField<AttackPattern>("attack"), 0,
                    districtBoards, variants, ReadField<ExpeditionTuning>("tuning"), ReadField<ExpeditionBoard[]>("generatedBoards"));
                loadout.weapon.id = "m24-test-weapon";
                turns.Start(0, ExpeditionDifficulty.Standard, 1749, "m24-test-dispatch", loadout, district, layout);
                check(turns);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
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
