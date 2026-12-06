using System;
using System.IO;
using System.Linq;
using Dandelion.Campaign;
using Dandelion.Expedition;
using NUnit.Framework;

namespace Dandelion.Tests
{
    public sealed class CampaignTests
    {
        private string folder;
        private CampaignStore store;
        private string profileId;

        [Test]
        public void CatalogIdsKeepLegacyCollectionsAndAllowNewDefinitionsWithoutEnumMembers()
        {
            ItemCatalog original = ItemCatalog.Current;
            var catalog = UnityEngine.Object.Instantiate(original);
            var enemies = UnityEngine.Object.Instantiate(original.Enemies);
            var district = UnityEngine.Object.Instantiate(DistrictDefinition.Load(CargoDistrict.LiveHolding));
            const System.Reflection.BindingFlags privateStatic = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var current = typeof(ItemCatalog).GetField("catalog", privateStatic);
            var reference = new UnityEditor.SerializedObject(catalog);
            reference.FindProperty("enemyCatalog").objectReferenceValue = enemies;
            reference.ApplyModifiedPropertiesWithoutUndo();
            try
            {
                current.SetValue(null, catalog);
                int gearId = catalog.ReserveContentId();
                catalog.AddGearDefinition(gearId, GearSlot.Armor);
                int cargoId = catalog.ReserveContentId();
                catalog.AddCargoDefinition(cargoId, true);
                int enemyId = catalog.ReserveContentId();
                enemies.AddEnemyDefinition(enemyId);

                var gear = new Gear { id = "fixture-armor", kind = (GearKind)gearId };
                var stock = new CargoStack { kind = (CargoKind)cargoId, quantity = 1 };
                Assert.That(gear.IsValid(), Is.True);
                Assert.That(gear.Slot, Is.EqualTo(GearSlot.Armor));
                Assert.That(stock.IsValid(), Is.True);
                Assert.That(FieldConsumable.Cargo(FieldConsumable.Action(stock.kind).Value), Is.EqualTo(stock.kind));
                Assert.That(ItemCatalog.IsEnemy((EnemyKind)enemyId), Is.True);

                var districtData = new UnityEditor.SerializedObject(district);
                var floor = districtData.FindProperty("floors").GetArrayElementAtIndex(0);
                int roomIndex = Array.FindIndex(district.floors[0].rooms, room => room.enemies.Length > 0);
                var room = floor.FindPropertyRelative("rooms").GetArrayElementAtIndex(roomIndex);
                var enemy = room.FindPropertyRelative("enemies").GetArrayElementAtIndex(0);
                enemy.FindPropertyRelative("kind").intValue = enemyId;
                districtData.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(DistrictLayout.TryGenerate(district, 31, out DistrictFloorLayout[] floors, out string error), Is.True, error);
                var generated = UnityEngine.JsonUtility.FromJson<DistrictFloorLayout>(UnityEngine.JsonUtility.ToJson(floors[0]));
                Assert.That(generated.IsValid(), Is.True);
                Assert.That(generated.enemies.Any(entry => (int)entry.kind == enemyId), Is.True);

                Change(progress =>
                {
                    progress.warehouse.Add(gear);
                    progress.StoredSupplies.Add(stock);
                    return true;
                });
                CampaignProgress roundTrip = Read();
                Assert.That(roundTrip.FindGear(gear.id).kind, Is.EqualTo(gear.kind));
                Assert.That(roundTrip.StoredSupplies.Exists(entry => entry.kind == stock.kind), Is.True);
                var collection = UnityEngine.JsonUtility.FromJson<CampaignCollection>("{\"gear\":1,\"enemies\":1}");
                collection.RegisterInventory(roundTrip);
                CatalogDiscovery.Add(enemyId, ref collection.enemies, ref collection.enemyIds);
                var read = UnityEngine.JsonUtility.FromJson<CampaignCollection>(UnityEngine.JsonUtility.ToJson(collection));
                Assert.That(read.Has(new ExpeditionItemChange(GearKind.BasicTool)), Is.True);
                Assert.That(read.Has(EnemyKind.Chicken), Is.True);
                Assert.That(read.Has(new ExpeditionItemChange(gear.kind)), Is.True);
                Assert.That(read.Has(new ExpeditionItemChange(stock.kind, 1)), Is.True);
                Assert.That(read.Has((EnemyKind)enemyId), Is.True);
                Assert.That(read.Has((EnemyKind)(enemyId % 64)), Is.False);
                Assert.That(UnityEngine.JsonUtility.FromJson<Gear>(UnityEngine.JsonUtility.ToJson(gear)).kind, Is.EqualTo(gear.kind));
            }
            finally
            {
                current.SetValue(null, original);
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(enemies);
                UnityEngine.Object.DestroyImmediate(district);
            }
        }

        [SetUp]
        public void NewCampaign()
        {
            folder = Path.Combine(UnityEngine.Application.temporaryCachePath, $"dandelion-campaign-{Guid.NewGuid():N}");
            store = new CampaignStore(folder);
            Assert.That(store.StartNew(4729, false), Is.EqualTo(CampaignChange.Applied));
            profileId = Read().profileId;
            Change(progress => { progress.orientationPassed = true; return true; });
        }

        [TearDown]
        public void ClearFixture()
        {
            if (!Directory.Exists(folder))
                return;
            foreach (string file in Directory.EnumerateFiles(folder))
                File.Delete(file);
            Directory.Delete(folder);
        }

        [Test]
        public void EvacuationRetriedAfterSaveFailureDepositsCargoAndCreditOnce()
        {
            ExpeditionState run = Depart(out CampaignDispatchSave adapter);
            Assert.That(run.loadout.AddMaterial(CargoKind.Cloth, 3), Is.True);
            var tool = new Gear { id = "qa-salvage", kind = GearKind.SalvageTool, rarity = GearRarity.Uncommon };
            Assert.That(run.loadout.AddGear(tool), Is.True);
            run.turn = 1;
            run.result = ExpeditionResult.Evacuated;
            run.experience = 8;
            run.vouchers = 7;

            using (LockProfile())
                Assert.That(adapter.Save(run), Is.False);
            CampaignProgress before = Read();
            Assert.That(before.HasDispatch, Is.True);
            Assert.That(before.experience, Is.Zero);
            Assert.That(before.cloth, Is.Zero);
            Assert.That(before.FindGear(tool.id), Is.Null);

            Assert.That(adapter.Save(run), Is.True);
            CampaignProgress settled = Read();
            Assert.That(settled.HasDispatch, Is.False);
            Assert.That(settled.clearCount, Is.EqualTo(1));
            Assert.That(settled.cloth, Is.EqualTo(3));
            Assert.That(settled.credits, Is.EqualTo(before.credits + 3));
            Assert.That(settled.experience, Is.EqualTo(8));
            Assert.That(settled.FindGear(tool.id), Is.Not.Null);
            Assert.That(adapter.Save(run), Is.True);
            Assert.That(Read().revision, Is.EqualTo(settled.revision));

            Change(CampaignRules.Expand);
            Change(progress => CampaignRules.Train(progress, true));
            Change(progress => CampaignRules.SelectGear(progress, tool.id, GearSlot.Weapon));
            ExpeditionState second = Depart(out _);
            Assert.That(second.loadout.capacity, Is.EqualTo(7));
            Assert.That(second.loadout.weapon.id, Is.EqualTo(tool.id));
            Assert.That(second.Attack, Is.EqualTo(4));
        }

        [Test]
        public void CollectionSavesAcquisitionsAndDefeatsOnlyWithCompletedTurns()
        {
            ExpeditionState run = Depart(out CampaignDispatchSave adapter);
            var sample = new ExpeditionItemChange(ResearchFormula.EchoCandy, 1);
            var supplies = new ExpeditionItemChange(CargoKind.DullingPowder, 2);
            run.turn = 1;
            run.recentEvents.Add(new ExpeditionEvent { turn = 1, item = sample });
            run.recentEvents.Add(new ExpeditionEvent { turn = 1, item = supplies });
            run.defeatedKinds |= 1UL << (int)EnemyKind.JokeVendor;
            using (LockProfile())
                Assert.That(adapter.Save(run), Is.False);
            Assert.That(Read().collection.Has(sample), Is.False);
            Assert.That(Read().collection.Has(EnemyKind.JokeVendor), Is.False);

            Assert.That(adapter.Save(run), Is.True);
            Assert.That(adapter.Save(run), Is.True);
            run.turn++;
            run.result = ExpeditionResult.Defeated;
            run.health = 0;
            Assert.That(adapter.Save(run), Is.True);
            CampaignProgress progress = Read();
            Assert.That(progress.collection.Has(sample), Is.True);
            Assert.That(progress.collection.Has(supplies), Is.True);
            Assert.That(progress.collection.Has(EnemyKind.JokeVendor), Is.True);
            Assert.That(progress.collection.Has(EnemyKind.FreezerKing), Is.False);

            Assert.That(store.StartNew(4730, true), Is.EqualTo(CampaignChange.Applied));
            Assert.That(Read().collection.Has(sample), Is.False);
            Assert.That(Read().collection.Has(EnemyKind.JokeVendor), Is.False);
        }

        [Test]
        public void CounterfeitCollectionUnlocksOnlyWhenUseIsSaved()
        {
            ExpeditionState run = Depart(out CampaignDispatchSave adapter);
            const CargoKind kind = CargoKind.CounterfeitExitLamp;
            var pickup = new ExpeditionItemChange(kind, 1);
            run.turn = 1;
            Assert.That(run.loadout.AddMaterial(kind, 1), Is.True);
            run.recentEvents.Add(new ExpeditionEvent { turn = run.turn, item = pickup });
            Assert.That(adapter.Save(run), Is.True);
            Assert.That(Read().collection.Has(pickup), Is.False);

            run.turn++;
            Assert.That(run.loadout.SpendMaterial(kind), Is.True);
            run.recentEvents.Add(new ExpeditionEvent { turn = run.turn, item = new ExpeditionItemChange(kind, -1) });
            using (LockProfile())
                Assert.That(adapter.Save(run), Is.False);
            Assert.That(Read().collection.Has(pickup), Is.False);
            Assert.That(adapter.Save(run), Is.True);
            Assert.That(Read().collection.Has(pickup), Is.True);
        }

        [Test]
        public void CollectionMigratesExistingStockAndKeepsBoughtSuppliesAfterSale()
        {
            CampaignProgress legacy = Read();
            legacy.collection = null;
            legacy.heatCloth = 2;
            File.WriteAllText(Path.Combine(folder, "campaign.json"), UnityEngine.JsonUtility.ToJson(legacy));
            var material = new ExpeditionItemChange(CargoKind.HeatCloth, 1);
            Assert.That(Read().collection.Has(material), Is.True);

            const CargoKind kind = CargoKind.RecoveryPotion;
            Change(progress => CampaignSupplyStorage.Buy(progress, kind, 1, false));
            Change(progress => CampaignSupplyStorage.Trade(progress, kind, 1, false, false));
            Assert.That(Read().collection.Has(new ExpeditionItemChange(kind, 1)), Is.True);
        }

        [Test]
        public void DefenseTrainingPersistsAndAppliesToDispatchAtFiveRanks()
        {
            Assert.That(Read().defenseRank, Is.Zero);
            Assert.That(CampaignRules.Train(Read(), TrainingAbility.Defense), Is.False);
            int cost = Enumerable.Range(0, 5).Sum(CampaignRules.GrowthCost);
            Change(progress => { progress.experience = cost + 100; return true; });
            int initialDefense = Read().PrepareLoadout().Defense;
            for (int rank = 0; rank < 5; rank++)
                Change(progress => CampaignRules.Train(progress, TrainingAbility.Defense));

            CampaignProgress trained = Read();
            Assert.That(trained.defenseRank, Is.EqualTo(5));
            Assert.That(trained.experience, Is.EqualTo(100));
            Assert.That(CampaignRules.Train(trained, TrainingAbility.Defense), Is.False);
            Assert.That(trained.attackRank, Is.Zero);
            Assert.That(trained.healthRank, Is.Zero);
            ExpeditionState run = Depart(out _);
            Assert.That(run.Defense, Is.EqualTo(initialDefense + 5 * CampaignRules.TrainingGain(TrainingAbility.Defense)));
        }

        [Test]
        public void SuccessfulEvacuationKeepsUnusedSuppliesAndReclaimsTheResearchSample()
        {
            Change(progress =>
            {
                progress.trapPocketUnlocked = true;
                progress.supplyPocketUnlocked = true;
                return CampaignSupplyStorage.Buy(progress, CargoKind.RecoveryPotion, 1, true);
            });
            ExpeditionState run = Depart(out CampaignDispatchSave adapter);
            Assert.That(run.loadout.HasMaterial(CargoKind.RecoveryPotion), Is.True);
            Assert.That(run.loadout.AddMaterial(CargoKind.CounterfeitRecoveryPotion, 1), Is.True);
            Assert.That(run.loadout.AddMaterial(CargoKind.ClipTrap, 1), Is.True);
            Assert.That(run.loadout.AddMaterial(CargoKind.DullingPowder, 1), Is.True);
            Assert.That(run.loadout.AddMaterial(CargoKind.Cloth, 2), Is.True);
            run.turn = 1;
            run.result = ExpeditionResult.Evacuated;
            run.hasTrialDrink = true;

            Assert.That(adapter.Save(run), Is.True);
            CampaignProgress saved = Read();
            Assert.That(saved.StoredSupplies, Is.Empty);
            Assert.That(saved.settlement.deposited.Select(stack => stack.kind), Is.EqualTo(new[] { CargoKind.Cloth }));
            Assert.That(saved.settlement.carried.Count, Is.EqualTo(4));
            Assert.That(saved.settlement.hasRecoveredSample, Is.True);
            Assert.That(saved.settlement.recoveredSample, Is.EqualTo(run.researchFormula));

            ExpeditionState next = Depart(out _);
            Assert.That(next.loadout.pack.Select(stack => stack.kind),
                Is.EquivalentTo(new[] { CargoKind.RecoveryPotion, CargoKind.DullingPowder }));
            Assert.That(next.loadout.trapPocket.kind, Is.EqualTo(CargoKind.ClipTrap));
            Assert.That(next.loadout.supplyPocket.kind, Is.EqualTo(CargoKind.CounterfeitRecoveryPotion));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EvacuationRebuildsCarriedGearLocationsFromTheLastTurn(bool discardedOriginal)
        {
            Change(progress => { progress.retainUnlocked = true; return true; });
            ExpeditionState run = Depart(out CampaignDispatchSave adapter);
            Gear original = run.loadout.weapon;
            var recovered = new Gear { id = "new-equipped", kind = GearKind.ServiceTool };
            var retained = new Gear { id = "new-retained", kind = GearKind.WorkVest };
            run.loadout.weapon = recovered;
            run.loadout.retained = CargoStack.ForGear(retained);
            if (discardedOriginal)
                run.floors[run.floor].groundCargo.Add(new GroundCargo { cell = run.player, stack = CargoStack.ForGear(original) });
            else
                Assert.That(run.loadout.AddGear(original), Is.True);
            Assert.That(run.loadout.AddMaterial(CargoKind.Cloth, 1), Is.True);
            Assert.That(run.loadout.AddMaterial(CargoKind.RecoveryPotion, 1), Is.True);
            run.turn++;
            run.result = ExpeditionResult.Evacuated;

            Assert.That(adapter.Save(run), Is.True);
            CampaignProgress saved = Read();
            Assert.That(saved.weaponId, Is.EqualTo(recovered.id));
            Assert.That(saved.GearPacked(original.id), Is.EqualTo(!discardedOriginal));
            Assert.That(saved.FindGear(original.id) == null, Is.EqualTo(discardedOriginal));
            Assert.That(saved.GearRetained(retained.id), Is.True);
            Assert.That(saved.settlement.equipped.Single().gear.id, Is.EqualTo(recovered.id));
            Assert.That(saved.settlement.deposited.Single().kind, Is.EqualTo(CargoKind.Cloth));
            Assert.That(saved.StoredSupplies, Is.Empty);
            ExpeditionLoadout next = Depart(out _).loadout;
            Assert.That(next.weapon.id, Is.EqualTo(recovered.id));
            Assert.That(next.retained.gear.id, Is.EqualTo(retained.id));
            Assert.That(next.HasMaterial(CargoKind.RecoveryPotion), Is.True);
        }

        [Test]
        public void SuppliesCanBeSoldOrDismantledFromTheSelectedStorage()
        {
            Change(progress =>
            {
                CampaignSupplyStorage.Deposit(progress, new CargoStack { kind = CargoKind.CounterfeitRecoveryPotion, quantity = 2 });
                return CampaignSupplyStorage.Move(progress, CargoKind.CounterfeitRecoveryPotion, 1, true) &&
                    CampaignSupplyStorage.Buy(progress, CargoKind.RecoveryPotion, 2, true);
            });
            CampaignProgress before = Read();
            Change(progress => CampaignSupplyStorage.Trade(progress, CargoKind.RecoveryPotion, 1, true, false));
            Change(progress => CampaignSupplyStorage.Trade(progress, CargoKind.CounterfeitRecoveryPotion, 1, true, true));
            Change(progress => CampaignSupplyStorage.Trade(progress, CargoKind.CounterfeitRecoveryPotion, 1, false, true));

            CampaignProgress after = Read();
            Assert.That(after.credits - before.credits, Is.EqualTo(ItemCatalog.Current.ResalePrice(CargoKind.RecoveryPotion)));
            Assert.That(after.parts - before.parts, Is.EqualTo(2 * ItemCatalog.Current.DismantleParts(CargoKind.CounterfeitRecoveryPotion)));
            Assert.That(CampaignSupplyStorage.Count(after.PackedSupplies, CargoKind.RecoveryPotion), Is.EqualTo(1));
            Assert.That(after.StoredSupplies, Is.Empty);
            Assert.That(CampaignSupplyStorage.Trade(after, CargoKind.CounterfeitRecoveryPotion, 1, true, true), Is.False);
        }

        [Test]
        public void DeathConsumesClaimButRetainedInsuranceSurvivesAndUninsuredGearIsLost()
        {
            Change(progress =>
            {
                foreach (GearKind kind in new[] { GearKind.ServiceTool, GearKind.WorkVest, GearKind.CrewBadge })
                {
                    Gear item = progress.CreateGear(kind);
                    progress.warehouse.Add(item);
                    CampaignRules.SelectGear(progress, item.id, item.Slot);
                    if (item.Slot != GearSlot.Charm)
                        CampaignRules.Insure(progress, item.id);
                }
                progress.retainUnlocked = true;
                return true;
            });
            ExpeditionState run = Depart(out CampaignDispatchSave adapter);
            string weapon = run.loadout.weapon.id;
            string armor = run.loadout.armor.id;
            string charm = run.loadout.charm.id;
            Assert.That(run.loadout.SwapEquippedWithRetained(GearSlot.Armor), Is.True);
            run.turn = 1;
            run.health = 0;
            run.result = ExpeditionResult.Defeated;
            run.experience = 3;
            run.bossDefeated = true;

            using (LockProfile())
                Assert.That(adapter.Save(run), Is.False);
            Assert.That(Read().FindGear(weapon).insured, Is.True);
            Assert.That(adapter.Save(run), Is.True);
            CampaignProgress settled = Read();
            Assert.That(settled.FindGear(weapon).insured, Is.False);
            Assert.That(settled.FindGear(armor).insured, Is.True);
            Assert.That(settled.FindGear(charm), Is.Null);
            Assert.That(settled.warehouse.Any(gear => gear.kind == GearKind.BasicTool), Is.True);
            Assert.That(settled.experience, Is.EqualTo(3));
            Assert.That(settled.bossUnlocked, Is.True);
            Assert.That(adapter.Save(run), Is.True);
            Assert.That(Read().revision, Is.EqualTo(settled.revision));
        }

        [Test]
        public void AbandoningReturnsTheEntireRetainedStack()
        {
            Change(progress => { progress.retainUnlocked = true; return true; });
            ExpeditionState run = Depart(out CampaignDispatchSave adapter);
            Assert.That(run.loadout.AddMaterial(CargoKind.Cloth, 3), Is.True);
            Assert.That(run.loadout.SwapPackWithRetained(0), Is.True);
            Assert.That(run.loadout.AddMaterial(CargoKind.Parts, 2), Is.True);
            run.turn = 1;
            Assert.That(adapter.Save(run), Is.True);
            Change(CampaignDispatchSave.Abandon);
            Assert.That(Read().cloth, Is.EqualTo(3));
            Assert.That(Read().parts, Is.EqualTo(4));
            Assert.That(Read().HasDispatch, Is.False);
        }

        [Test]
        public void EvacuationKeepsPolicyActiveAndDepotCanSellOrDismantleNonStarterGear()
        {
            Change(progress =>
            {
                Gear item = progress.CreateGear(GearKind.WorkVest);
                progress.warehouse.Add(item);
                return CampaignRules.SelectGear(progress, item.id, item.Slot) && CampaignRules.Insure(progress, item.id);
            });
            ExpeditionState run = Depart(out CampaignDispatchSave save);
            string armor = run.loadout.armor.id;
            run.turn = 1;
            run.result = ExpeditionResult.Evacuated;
            Assert.That(save.Save(run), Is.True);
            CampaignProgress returned = Read();
            Assert.That(returned.FindGear(armor).insured, Is.True);

            string starter = returned.weaponId;
            Assert.That(store.Update(profileId, p => CampaignRules.Trade(p, starter, true)), Is.EqualTo(CampaignChange.Unavailable));
            Assert.That(store.Update(profileId, p => CampaignRules.Trade(p, starter, false)), Is.EqualTo(CampaignChange.Unavailable));
            int sale = returned.FindGear(armor).SalePrice;
            Change(progress => CampaignRules.Trade(progress, armor, false));
            Assert.That(Read().armorId, Is.Empty.Or.Null);
            Assert.That(Read().credits, Is.EqualTo(returned.credits + sale));
            Change(progress => CampaignRules.Craft(progress, GearKind.CrewBadge, false));
            CampaignProgress crafted = Read();
            Gear badge = crafted.warehouse.Last();
            Change(progress => CampaignRules.Trade(progress, badge.id, true));
            Assert.That(Read().parts, Is.EqualTo(crafted.parts + 1 + (int)badge.rarity));
            Assert.That(Read().FindGear(badge.id), Is.Null);
        }

        [Test]
        public void RecoveringACorruptCampaignRetainsTheRejectedFile()
        {
            Change(progress => { progress.experience = 8; return true; });
            Change(progress => CampaignRules.Train(progress, true));
            string current = Path.Combine(folder, "campaign.json");
            File.WriteAllText(current, "{broken");
            Assert.That(store.Read(out _), Is.EqualTo(CheckpointStatus.Unreadable));
            Assert.That(store.ReadPrevious(out CampaignProgress backup), Is.EqualTo(CheckpointStatus.Ready));
            Assert.That(backup.experience, Is.EqualTo(8));
            Assert.That(store.RestorePrevious(), Is.True);
            Assert.That(Read().experience, Is.EqualTo(8));
            string archive = Directory.GetFiles(folder, "campaign.json.rejected-*").Single();
            Assert.That(File.ReadAllText(archive), Is.EqualTo("{broken"));
        }

        [Test]
        public void UpgradingAnInsuredItemChargesOnlyTheAdditionalPremium()
        {
            Change(progress =>
            {
                Gear item = progress.CreateGear(GearKind.WorkVest, GearRarity.Uncommon);
                progress.warehouse.Add(item);
                return CampaignRules.Insure(progress, item.id);
            });
            CampaignProgress before = Read();
            Gear vest = before.warehouse.Last();
            int delta = vest.PremiumAt(1) - vest.Premium;
            Assert.That(delta, Is.GreaterThan(0));

            Change(progress => CampaignRules.Upgrade(progress, vest.id));
            CampaignProgress after = Read();
            Assert.That(after.credits, Is.EqualTo(before.credits - delta));
            Assert.That(after.parts, Is.EqualTo(before.parts - 1));
            Assert.That(after.FindGear(vest.id).level, Is.EqualTo(1));
            Assert.That(after.FindGear(vest.id).insured, Is.True);
        }

        [TestCase(false, 60, 30, 10)]
        [TestCase(true, 45, 35, 20)]
        public void CraftingDisplaysAndUsesTheExpectedOdds(bool boosted, int common, int uncommon, int rare)
        {
            var counts = Enumerable.Range(0, 100).Select(value => CampaignRules.ResolveRarity(value, boosted)).ToArray();
            Assert.That(counts.Count(x => x == GearRarity.Common), Is.EqualTo(common));
            Assert.That(counts.Count(x => x == GearRarity.Uncommon), Is.EqualTo(uncommon));
            Assert.That(counts.Count(x => x == GearRarity.Rare), Is.EqualTo(rare));
            string odds = CampaignRules.Odds(boosted);
            Assert.That(odds, Does.Contain($"{common}% common").And.Contain($"{uncommon}% uncommon").And.Contain($"{rare}% rare"));
            int random = Read().craftRandom;
            GearRarity expected = CampaignRules.ResolveRarity(DeterministicRoll.Next(ref random, 100), boosted);

            using (LockProfile())
                Assert.That(store.Update(profileId, p => CampaignRules.Craft(p, GearKind.ServiceTool, boosted)), Is.EqualTo(CampaignChange.SaveFailed));
            Assert.That(Read().warehouse.Count, Is.EqualTo(1));
            Change(progress => CampaignRules.Craft(progress, GearKind.ServiceTool, boosted));
            CampaignProgress crafted = Read();
            Assert.That(crafted.warehouse.Last().rarity, Is.EqualTo(expected));
            Assert.That(crafted.craftRandom, Is.EqualTo(random));
            Assert.That(crafted.parts, Is.EqualTo(2));
            Assert.That(crafted.specimens, Is.EqualTo(boosted ? 0 : 1));
        }

        [Test]
        public void DistrictFirstClearsUnlockTheMainRouteWithoutAnEquipmentRequirement()
        {
            Assert.That(CampaignRules.DistrictRequirement(Read(), CargoDistrict.LiveHolding), Is.Null);
            Assert.That(CampaignRules.DistrictRequirement(Read(), CargoDistrict.Equipment), Is.Not.Null);
            Assert.That(CampaignRules.DistrictRequirement(Read(), CargoDistrict.ColdChain), Is.Not.Null);
            Assert.That(CampaignRules.DistrictRequirement(Read(), CargoDistrict.AnomalyArchive), Is.Not.Null);
            Assert.That(CampaignRules.DistrictRequirement(Read(), CargoDistrict.AfterHours), Is.Not.Null);
            Assert.That(CampaignRules.DistrictRequirement(Read(), CargoDistrict.Receiving), Is.Not.Null);
            Finish(Depart(out CampaignDispatchSave holding, CargoDistrict.LiveHolding), holding);
            Assert.That(CampaignRules.DistrictRequirement(Read(), CargoDistrict.Equipment), Is.Null);
            Finish(Depart(out CampaignDispatchSave equipment, CargoDistrict.Equipment), equipment);
            Assert.That(CampaignRules.DistrictRequirement(Read(), CargoDistrict.ColdChain), Is.Null);
            Finish(Depart(out CampaignDispatchSave coldChain, CargoDistrict.ColdChain), coldChain);
            Assert.That(CampaignRules.DistrictRequirement(Read(), CargoDistrict.AnomalyArchive), Is.Null);
            Finish(Depart(out CampaignDispatchSave archive, CargoDistrict.AnomalyArchive), archive);
            Assert.That(Read().HasCleared(CargoDistrict.AnomalyArchive), Is.True);
            Assert.That(CampaignRules.DistrictRequirement(Read(), CargoDistrict.LiveHolding), Is.Null);

            static void Finish(ExpeditionState run, CampaignDispatchSave save)
            {
                run.turn++;
                run.result = ExpeditionResult.Evacuated;
                Assert.That(save.Save(run), Is.True);
            }
        }

        [TestCase(CargoDistrict.Receiving)]
        [TestCase(CargoDistrict.AfterHours)]
        public void ActiveLegacyDistrictCanSettleAfterRemovalFromDispatchMenu(CargoDistrict district)
        {
            ExpeditionState run = Depart(out CampaignDispatchSave adapter);
            Change(progress =>
            {
                run.district = district;
                progress.activeCheckpoint = UnityEngine.JsonUtility.ToJson(run);
                return true;
            });
            Assert.That(adapter.Read(out ExpeditionState resumed), Is.EqualTo(CheckpointStatus.Ready));
            resumed.turn++;
            resumed.result = ExpeditionResult.Evacuated;
            Assert.That(adapter.Save(resumed), Is.True);
            Assert.That(Read().HasCleared(district), Is.True);
        }

        [TestCase(ExpeditionResult.Evacuated)]
        [TestCase(ExpeditionResult.Defeated)]
        public void BrokenBadgeIsRemovedEvenWhenItWasInsured(ExpeditionResult result)
        {
            Change(CampaignRules.BuySubstituteBadge);
            string id = Read().warehouse.Single(gear => gear.kind == GearKind.SubstituteBadge).id;
            Change(progress => CampaignRules.SelectGear(progress, id, GearSlot.Charm));
            Change(progress => CampaignRules.Insure(progress, id));
            ExpeditionState run = Depart(out CampaignDispatchSave save);
            run.loadout.charm = null;
            run.destroyedBadgeId = id;
            run.turn++;
            run.result = result;
            run.health = result == ExpeditionResult.Defeated ? 0 : 1;
            Assert.That(save.Save(run), Is.True);
            Assert.That(Read().FindGear(id), Is.Null);
            Assert.That(save.Settlement.claims, Is.Zero);
        }

        [Test]
        public void SpecializedPocketsUnlockedAtDepotSaveAndSupplyTheNextDispatch()
        {
            Change(p => { p.cloth = 3; return true; });
            Change(p => CampaignRules.UnlockPocket(p, true));
            Change(p => CampaignRules.UnlockPocket(p, false));
            Assert.That(Read().credits, Is.EqualTo(40));
            Assert.That(CampaignRules.CanUnlockPocket(Read(), true), Is.False);

            ExpeditionState run = Depart(out CampaignDispatchSave adapter);
            foreach (CargoKind kind in new[] { CargoKind.Cloth, CargoKind.Parts, CargoKind.Strap, CargoKind.Specimen, CargoKind.Spring, CargoKind.HeatCloth })
                Assert.That(run.loadout.AddMaterial(kind, 1), Is.True);
            Assert.That(run.loadout.AddMaterial(CargoKind.ClipTrap, 1), Is.True);
            Assert.That(run.loadout.AddMaterial(CargoKind.DullingPowder, 1), Is.True);
            run.turn++;
            Assert.That(adapter.Save(run), Is.True);
            Assert.That(adapter.Read(out ExpeditionState restored), Is.EqualTo(CheckpointStatus.Ready));
            Assert.That(restored.loadout.pack, Has.Count.EqualTo(6));
            Assert.That(restored.loadout.trapPocket.kind, Is.EqualTo(CargoKind.ClipTrap));
            Assert.That(restored.loadout.supplyPocket.kind, Is.EqualTo(CargoKind.DullingPowder));
            Assert.That(restored.loadout.SpendMaterial(CargoKind.ClipTrap), Is.True);
            Assert.That(restored.loadout.HasMaterial(CargoKind.ClipTrap), Is.False);
        }

        private ExpeditionState Depart(out CampaignDispatchSave adapter, CargoDistrict district = CargoDistrict.Trial)
        {
            CampaignProgress profile = Read();
            var run = new ExpeditionState
            {
                dispatchId = Guid.NewGuid().ToString("N"),
                loadout = profile.PrepareLoadout(),
                seed = 341,
                randomState = 341,
                district = district,
                floors = new() { new FloorProgress(), new FloorProgress() }
            };
            run.health = run.HealthLimit;
            adapter = new CampaignDispatchSave(store, profileId, run.dispatchId, profile.revision);
            Assert.That(adapter.Save(run), Is.True);
            Assert.That(adapter.Read(out ExpeditionState resumed), Is.EqualTo(CheckpointStatus.Ready));
            Assert.That(resumed.loadout.IsValid(), Is.True);
            Assert.That(resumed.loadout.armor?.id, Is.EqualTo(run.loadout.armor?.id));
            return run;
        }

        [Test]
        public void ExclusiveRecipeRequiresAndConsumesItsOwnMaterial()
        {
            CampaignProgress progress = CampaignProgress.New(731);
            ItemCatalog.CraftRecipe recipe = ItemCatalog.Current.Recipe(GearKind.LinkCharm);
            int initialParts = progress.parts;

            Assert.That(CampaignRules.CanCraft(progress, recipe, false), Is.False);
            Assert.That(CampaignRules.Craft(progress, GearKind.LinkCharm, false), Is.False);
            Assert.That(progress.parts, Is.EqualTo(initialParts));
            progress.storedMaterials.Add(new CargoStack { kind = CargoKind.PalletDrivePin, quantity = 2 });

            Assert.That(CampaignRules.CanCraft(progress, recipe, false), Is.True);
            Assert.That(CampaignRules.Craft(progress, GearKind.LinkCharm, false), Is.True);
            Assert.That(progress.parts, Is.EqualTo(initialParts - recipe.parts));
            Assert.That(progress.MaterialQuantity(CargoKind.PalletDrivePin), Is.EqualTo(1));
        }

        [Test]
        public void RepeatedAndBoostedIngredientsUseOneCombinedCost()
        {
            var recipe = new ItemCatalog.CraftRecipe
            {
                parts = 2,
                boostSpecimens = 3,
                materials = new[]
                {
                    new ItemCatalog.MaterialAmount { kind = CargoKind.Parts, quantity = 4 },
                    new ItemCatalog.MaterialAmount { kind = CargoKind.Specimen, quantity = 2 }
                }
            };

            Assert.That(recipe.Requirements(false).Single(item => item.kind == CargoKind.Parts).quantity, Is.EqualTo(6));
            Assert.That(recipe.Requirements(true).Single(item => item.kind == CargoKind.Specimen).quantity, Is.EqualTo(5));
        }

        private CampaignProgress Read()
        {
            Assert.That(store.Read(out CampaignProgress profile), Is.EqualTo(CheckpointStatus.Ready));
            return profile;
        }

        private void Change(Func<CampaignProgress, bool> change) =>
            Assert.That(store.Update(profileId, change), Is.EqualTo(CampaignChange.Applied));

        private FileStream LockProfile() => File.Open(Path.Combine(folder, "campaign.lock"), FileMode.Open, FileAccess.Write, FileShare.None);
    }
}
