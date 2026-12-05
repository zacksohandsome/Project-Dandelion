using System.Collections.Generic;
using System.Linq;
using Dandelion.Expedition;
using UnityEngine;

namespace Dandelion.Campaign
{
    public enum DispatchLossOutcome { Retained, Insured, Lost }

    public static class CampaignRules
    {
        private static ItemCatalog.EconomyBalance Economy => ItemCatalog.Current.Economy;
        public static int RetainCloth => Economy.retainedCloth;
        public static int RetainCredits => Economy.retainedCredits;
        public static int PocketCredits => Economy.pocketCredits;
        public static int TrapPocketParts => Economy.trapPocketParts;
        public static int SupplyPocketCloth => Economy.supplyPocketCloth;

        public static int GrowthCost(int rank) => Economy.trainingCost + rank * Economy.trainingCostPerRank;
        public static int TrainingCap(TrainingAbility ability) => ability switch
        {
            TrainingAbility.Attack => Economy.attackTrainingCap,
            TrainingAbility.Health => Economy.healthTrainingCap,
            TrainingAbility.Defense => Economy.defenseTrainingCap,
            _ => throw new System.ArgumentOutOfRangeException(nameof(ability))
        };

        public static int TrainingGain(TrainingAbility ability) => ability switch
        {
            TrainingAbility.Attack => Economy.attackTrainingGain,
            TrainingAbility.Health => Economy.healthTrainingGain,
            TrainingAbility.Defense => Economy.defenseTrainingGain,
            _ => throw new System.ArgumentOutOfRangeException(nameof(ability))
        };

        public static int TrainingRank(CampaignProgress progress, TrainingAbility ability) => ability switch
        {
            TrainingAbility.Attack => progress.attackRank,
            TrainingAbility.Health => progress.healthRank,
            TrainingAbility.Defense => progress.defenseRank,
            _ => throw new System.ArgumentOutOfRangeException(nameof(ability))
        };

        public static bool CanTrain(CampaignProgress progress, TrainingAbility ability) =>
            !progress.HasDispatch && TrainingRank(progress, ability) < TrainingCap(ability) &&
            progress.experience >= GrowthCost(TrainingRank(progress, ability));
        public static int PackCost(int capacity) => Economy.packExpansionCost + (capacity - ExpeditionLoadout.InitialCapacity) * Economy.packExpansionCostPerSlot;

        private static (int Common, int Uncommon) CraftOdds(bool extra)
        {
            int common = Mathf.Clamp(extra ? Economy.boostedCommonChance : Economy.commonChance, 0, 100);
            int uncommon = Mathf.Clamp(extra ? Economy.boostedUncommonChance : Economy.uncommonChance, 0, 100 - common);
            return (common, uncommon);
        }

        public static string Odds(bool extra)
        {
            var (common, uncommon) = CraftOdds(extra);
            return GameText.Get("workshop.odds", "{0}% common / {1}% uncommon / {2}% rare", common, uncommon, 100 - common - uncommon);
        }

        public static GearRarity ResolveRarity(int roll, bool extra)
        {
            var (common, uncommon) = CraftOdds(extra);
            if (roll < common)
                return GearRarity.Common;
            return roll < common + uncommon ? GearRarity.Uncommon : GearRarity.Rare;
        }

        public static bool SelectGear(CampaignProgress progress, string id, GearSlot slot)
        {
            Gear gear = progress.FindGear(id);
            if (progress.HasDispatch || (!string.IsNullOrEmpty(id) && (gear == null || gear.Slot != slot)))
                return false;
            switch (slot)
            {
                case GearSlot.Weapon: progress.weaponId = id; break;
                case GearSlot.Armor: progress.armorId = id; break;
                case GearSlot.Charm: progress.charmId = id; break;
            }
            if (!string.IsNullOrEmpty(id))
                progress.UnpackGear(id);
            return true;
        }

        public static bool SelectSpare(CampaignProgress progress, string id)
        {
            if (progress.HasDispatch || (!string.IsNullOrEmpty(id) &&
                (progress.FindGear(id) == null || id == progress.weaponId || id == progress.armorId || id == progress.charmId ||
                 (string.IsNullOrEmpty(progress.spareId) && !progress.GearPacked(id) && progress.DraftPackUsed >= progress.packCapacity))))
                return false;
            if (!string.IsNullOrEmpty(id))
                progress.UnpackGear(id);
            progress.spareId = id;
            return true;
        }

        public static bool PackGear(CampaignProgress progress, string id, bool pack)
        {
            if (progress.HasDispatch || progress.FindGear(id) == null)
                return false;
            if (!pack)
            {
                if (!progress.GearPacked(id) && !progress.GearRetained(id))
                    return false;
                progress.UnpackGear(id);
                return true;
            }
            if (progress.GearPacked(id) || progress.GearRetained(id) || progress.DraftPackUsed >= progress.packCapacity ||
                id == progress.weaponId || id == progress.armorId || id == progress.charmId)
                return false;
            progress.PackedGear.Add(id);
            return true;
        }

        public static bool EquipStoredGear(CampaignProgress progress, string id, bool fromPack)
        {
            Gear item = progress.FindGear(id);
            bool retained = progress.GearRetained(id);
            if (item == null || progress.HasDispatch || (progress.GearPacked(id) || retained) != fromPack)
                return false;
            string old = EquippedId(progress, item.Slot);
            if (old == id || !SelectGear(progress, id, item.Slot))
                return false;
            if (retained)
            {
                progress.nextRetainedGearId = old;
                return true;
            }
            return !fromPack || string.IsNullOrEmpty(old) || PackGear(progress, old, true);
        }

        public static bool UnequipStoredGear(CampaignProgress progress, GearSlot slot, bool toPack)
        {
            string id = EquippedId(progress, slot);
            if (string.IsNullOrEmpty(id) || progress.HasDispatch || (toPack && progress.DraftPackUsed >= progress.packCapacity))
                return false;
            return SelectGear(progress, null, slot) && (!toPack || PackGear(progress, id, true));
        }

        public static string EquippedId(CampaignProgress progress, GearSlot slot) => slot switch
        {
            GearSlot.Weapon => progress.weaponId,
            GearSlot.Armor => progress.armorId,
            _ => progress.charmId
        };

        public static bool Insure(CampaignProgress progress, string id)
        {
            Gear gear = progress.FindGear(id);
            if (progress.HasDispatch || gear == null || gear.insured || gear.Premium == 0 || progress.credits < gear.Premium)
                return false;
            progress.credits -= gear.Premium;
            gear.insured = true;
            return true;
        }

        public static bool Upgrade(CampaignProgress progress, string id)
        {
            Gear gear = progress.FindGear(id);
            if (progress.HasDispatch || gear == null || gear.level >= gear.UpgradeLimit)
                return false;
            int cost = gear.UpgradeParts;
            int premiumDelta = gear.UpgradePremium;
            if (progress.parts < cost || progress.credits < premiumDelta)
                return false;
            progress.parts -= cost;
            progress.credits -= premiumDelta;
            gear.level++;
            return true;
        }

        public static bool Trade(CampaignProgress progress, string id, bool dismantle)
        {
            Gear gear = progress.FindGear(id);
            if (progress.HasDispatch || gear == null || gear.kind == GearKind.BasicTool)
                return false;
            if (dismantle)
                progress.parts += gear.DismantleYield;
            else
                progress.credits += gear.SalePrice;
            RemoveGear(progress, id);
            return true;
        }

        public static bool CanCraft(CampaignProgress progress, ItemCatalog.CraftRecipe recipe, bool extra) =>
            !progress.HasDispatch && recipe != null && (!extra || recipe.SupportsBoosted) &&
            recipe.Requirements(extra).All(requirement => progress.MaterialQuantity(requirement.kind) >= requirement.quantity);

        public static bool Craft(CampaignProgress progress, GearKind kind, bool extra) => Craft(progress, kind, extra, out _);

        public static bool Craft(CampaignProgress progress, GearKind kind, bool extra, out Gear crafted)
        {
            crafted = null;
            ItemCatalog.CraftRecipe recipe = ItemCatalog.Current.Recipe(kind);
            if (progress.HasDispatch || recipe == null)
                return false;
            ItemCatalog.MaterialAmount[] requirements = recipe.Requirements(extra).ToArray();
            if (requirements.Any(requirement => progress.MaterialQuantity(requirement.kind) < requirement.quantity))
                return false;
            foreach (ItemCatalog.MaterialAmount requirement in requirements)
                progress.ChangeMaterialQuantity(requirement.kind, -requirement.quantity);
            int roll = DeterministicRoll.Next(ref progress.craftRandom, 100);
            crafted = progress.CreateGear(kind, ResolveRarity(roll, extra));
            progress.warehouse.Add(crafted);
            return true;
        }

        public static bool CraftSupply(CampaignProgress progress, CargoKind kind)
        {
            ItemCatalog catalog = ItemCatalog.Current;
            ItemCatalog.CraftRecipe recipe = catalog.Recipe(kind);
            if (!CampaignSupplyStorage.IsSupply(kind) || !CanCraft(progress, recipe, false))
                return false;
            foreach (ItemCatalog.MaterialAmount requirement in recipe.Requirements(false))
                progress.ChangeMaterialQuantity(requirement.kind, -requirement.quantity);
            CampaignSupplyStorage.Deposit(progress, new CargoStack { kind = kind, quantity = catalog.CraftedQuantity(kind) });
            return true;
        }

        public static bool BuySubstituteBadge(CampaignProgress progress)
        {
            int price = ItemCatalog.Current.Balance(GearKind.SubstituteBadge).creditValue;
            if (progress.HasDispatch || price <= 0 || progress.credits < price)
                return false;
            progress.credits -= price;
            progress.warehouse.Add(progress.CreateGear(GearKind.SubstituteBadge, GearRarity.Common));
            return true;
        }

        public static bool Train(CampaignProgress progress, bool attack) =>
            Train(progress, attack ? TrainingAbility.Attack : TrainingAbility.Health);

        // 據點按下升級後檢查等級與 XP，再更新角色存檔。CampaignProgress.PrepareLoadout 會帶入下一趟出勤。
        public static bool Train(CampaignProgress progress, TrainingAbility ability)
        {
            if (!CanTrain(progress, ability))
                return false;
            progress.experience -= GrowthCost(TrainingRank(progress, ability));
            switch (ability)
            {
                case TrainingAbility.Attack: progress.attackRank++; break;
                case TrainingAbility.Health: progress.healthRank++; break;
                case TrainingAbility.Defense: progress.defenseRank++; break;
            }
            return true;
        }

        public static bool Expand(CampaignProgress progress)
        {
            int cost = PackCost(progress.packCapacity);
            if (progress.HasDispatch || progress.packCapacity >= ExpeditionLoadout.MaximumCapacity || progress.cloth < cost)
                return false;
            progress.cloth -= cost;
            progress.packCapacity++;
            return true;
        }

        public static bool UnlockRetain(CampaignProgress progress)
        {
            if (progress.HasDispatch || progress.retainUnlocked || progress.cloth < RetainCloth || progress.credits < RetainCredits)
                return false;
            progress.cloth -= RetainCloth;
            progress.credits -= RetainCredits;
            progress.retainUnlocked = true;
            return true;
        }

        public static bool IssueBasicTool(CampaignProgress progress)
        {
            if (progress.HasDispatch || progress.warehouse.Exists(item => item.kind == GearKind.BasicTool))
                return false;
            progress.warehouse.Add(progress.CreateGear(GearKind.BasicTool));
            return true;
        }

        public static bool CanUnlockPocket(CampaignProgress progress, bool trap) =>
            !progress.HasDispatch && progress.credits >= PocketCredits &&
            (trap ? !progress.trapPocketUnlocked && progress.parts >= TrapPocketParts :
                !progress.supplyPocketUnlocked && progress.cloth >= SupplyPocketCloth);

        public static bool UnlockPocket(CampaignProgress progress, bool trap)
        {
            if (!CanUnlockPocket(progress, trap))
                return false;
            progress.credits -= PocketCredits;
            if (trap)
            {
                progress.parts -= TrapPocketParts;
                progress.trapPocketUnlocked = true;
            }
            else
            {
                progress.cloth -= SupplyPocketCloth;
                progress.supplyPocketUnlocked = true;
            }
            return true;
        }

        public static string DistrictRequirement(CampaignProgress progress, CargoDistrict district) => district switch
        {
            CargoDistrict.Trial or CargoDistrict.LiveHolding => null,
            CargoDistrict.Equipment when progress.HasCleared(CargoDistrict.LiveHolding) => null,
            CargoDistrict.ColdChain when progress.HasCleared(CargoDistrict.Equipment) => null,
            CargoDistrict.AnomalyArchive when progress.HasCleared(CargoDistrict.ColdChain) => null,
            CargoDistrict.Equipment => "Evacuate from Live holding.",
            CargoDistrict.ColdChain => "先從故障設備區撤離。",
            CargoDistrict.AnomalyArchive => "先從冷鏈退貨倉撤離。",
            _ => "Unavailable district."
        };

        public static IEnumerable<(CargoStack Item, DispatchLossOutcome Outcome)> DispatchLosses(CampaignProgress progress, ExpeditionState state)
        {
            var shown = new HashSet<string>();
            CargoStack retained = state.loadout.retained;
            if (retained != null)
            {
                if (retained.gear != null)
                    shown.Add(retained.gear.id);
                yield return (retained, DispatchLossOutcome.Retained);
            }
            foreach (string id in progress.dispatchedGear)
            {
                Gear gear = progress.FindGear(id);
                if (gear != null && shown.Add(id))
                    yield return (CargoStack.ForGear(gear), gear.insured && state.destroyedBadgeId != id
                        ? DispatchLossOutcome.Insured : DispatchLossOutcome.Lost);
            }
            foreach (Gear gear in state.loadout.AllGear())
                if (shown.Add(gear.id))
                    yield return (CargoStack.ForGear(gear), DispatchLossOutcome.Lost);
            foreach (CargoStack stack in state.loadout.pack)
                if (stack.gear == null)
                    yield return (stack, DispatchLossOutcome.Lost);
            if (state.loadout.trapPocket != null)
                yield return (state.loadout.trapPocket, DispatchLossOutcome.Lost);
            if (state.loadout.supplyPocket != null)
                yield return (state.loadout.supplyPocket, DispatchLossOutcome.Lost);
            foreach (FloorProgress floor in state.floors)
            {
                if (floor.groundCargo == null)
                    continue;
                foreach (GroundCargo cargo in floor.groundCargo)
                    if (cargo.stack != null && (cargo.stack.gear == null ? cargo.wasCarried : shown.Add(cargo.stack.gear.id)))
                        yield return (cargo.stack, DispatchLossOutcome.Lost);
            }
        }

        public static string DispatchLossLabel(DispatchLossOutcome outcome) => outcome switch
        {
            DispatchLossOutcome.Retained => GameText.Get("abandon.retained", "Kept by the retained slot"),
            DispatchLossOutcome.Insured => GameText.Get("abandon.insured", "Recovered by insurance"),
            _ => GameText.Get("abandon.lost", "Will be lost")
        };

        public static void Settle(CampaignProgress progress, ExpeditionState state)
        {
            var returned = new HashSet<string>();
            var retained = state.loadout.retained;
            bool evacuated = state.result == ExpeditionResult.Evacuated;
            var receipt = new ExpeditionSettlement { result = state.result, experience = state.experience, retained = retained };
            if (evacuated)
            {
                RestoreEvacuatedLoadout(progress, state.loadout, returned, receipt);
                progress.nextTrapPocket = CarrySupply(state.loadout.trapPocket, receipt);
                progress.nextSupplyPocket = CarrySupply(state.loadout.supplyPocket, receipt);
                receipt.hasRecoveredSample = state.hasTrialDrink;
                receipt.recoveredSample = state.researchFormula;
                receipt.credits = (int)((long)state.vouchers * Economy.voucherExchangePercent / 100);
                progress.credits += receipt.credits;
                progress.clearCount++;
                if (state.district != CargoDistrict.Trial)
                    progress.clearedDistricts |= 1 << (int)state.district;
                progress.evacuatedWithBossTool |= state.district == CargoDistrict.LiveHolding && state.bossToolTaken &&
                    returned.Contains(state.dispatchId + "-salvage");
            }
            if (evacuated)
            {
                foreach (string id in progress.dispatchedGear)
                {
                    if (returned.Contains(id))
                        continue;
                    RemoveGear(progress, id);
                    receipt.lost++;
                }
            }
            else
            {
                progress.nextRetainedGearId = null;
                if (retained?.gear is Gear gearInRetained)
                {
                    if (RegisterReturnedGear(progress, gearInRetained, returned))
                        receipt.deposited.Add(retained);
                }
                else if (retained != null)
                    DepositMaterial(progress, retained, receipt);
                foreach (var loss in DispatchLosses(progress, state))
                {
                    if (loss.Outcome == DispatchLossOutcome.Retained || loss.Item.gear == null)
                        continue;
                    Gear gear = loss.Item.gear;
                    if (loss.Outcome == DispatchLossOutcome.Insured)
                    {
                        gear.insured = false;
                        receipt.claims++;
                    }
                    else
                    {
                        RemoveGear(progress, gear.id);
                        receipt.lost++;
                    }
                }
            }

            progress.experience += state.experience;
            progress.bossUnlocked |= state.bossDefeated;
            progress.activeCheckpoint = null;
            progress.dispatchedGear.Clear();
            while (progress.DraftPackUsed > progress.packCapacity &&
                (progress.PackedGear.Count > 0 || !string.IsNullOrEmpty(progress.spareId)))
            {
                if (progress.PackedGear.Count > 0)
                    progress.PackedGear.RemoveAt(progress.PackedGear.Count - 1);
                else
                    progress.spareId = null;
            }
            progress.settledDispatch = state.dispatchId;
            progress.settlement = receipt;
            progress.settlementSummary = null;
        }

        // 倉庫清冊保存裝備實體，配裝和攜帶欄位依撤離當下的位置重建。
        private static void RestoreEvacuatedLoadout(CampaignProgress progress, ExpeditionLoadout loadout,
            HashSet<string> returned, ExpeditionSettlement receipt)
        {
            progress.ClearCarriedSupplies();
            progress.PackedGear.Clear();
            progress.spareId = null;
            progress.weaponId = loadout.weapon?.id;
            progress.armorId = loadout.armor?.id;
            progress.charmId = loadout.charm?.id;
            progress.nextRetainedGearId = loadout.retained?.gear?.id;

            foreach (Gear gear in loadout.EquippedGear())
            {
                RegisterReturnedGear(progress, gear, returned);
                receipt.equipped.Add(CargoStack.ForGear(gear));
            }
            foreach (CargoStack stack in loadout.pack)
            {
                if (stack.gear is Gear gear)
                {
                    RegisterReturnedGear(progress, gear, returned);
                    progress.PackedGear.Add(gear.id);
                    receipt.carried.Add(stack);
                }
                else if (CampaignSupplyStorage.IsSupply(stack.kind))
                    progress.PackedSupplies.Add(CarrySupply(stack, receipt));
                else
                    DepositMaterial(progress, stack, receipt);
            }

            CargoStack retained = loadout.retained;
            if (retained?.gear is Gear retainedGear)
            {
                RegisterReturnedGear(progress, retainedGear, returned);
                receipt.carried.Add(retained);
            }
            else if (retained != null && CampaignSupplyStorage.IsSupply(retained.kind))
                progress.nextRetainedSupply = CarrySupply(retained, receipt);
            else if (retained != null)
                DepositMaterial(progress, retained, receipt);
        }

        private static CargoStack CarrySupply(CargoStack stack, ExpeditionSettlement receipt)
        {
            if (stack == null)
                return null;
            var copy = new CargoStack { kind = stack.kind, quantity = stack.quantity };
            receipt.carried.Add(copy);
            return copy;
        }

        private static bool RegisterReturnedGear(CampaignProgress progress, Gear gear, HashSet<string> handled)
        {
            if (!handled.Add(gear.id) || progress.FindGear(gear.id) != null)
                return false;
            progress.warehouse.Add(gear);
            return true;
        }

        private static void DepositMaterial(CampaignProgress progress, CargoStack stack, ExpeditionSettlement receipt)
        {
            if (!CampaignProgress.IsMaterial(stack.kind) && !CampaignSupplyStorage.IsSupply(stack.kind))
                return;
            progress.ChangeMaterialQuantity(stack.kind, stack.quantity);
            receipt.deposited.Add(stack);
        }

        private static void RemoveGear(CampaignProgress progress, string id)
        {
            progress.warehouse.RemoveAll(item => item.id == id);
            if (progress.weaponId == id) progress.weaponId = null;
            if (progress.armorId == id) progress.armorId = null;
            if (progress.charmId == id) progress.charmId = null;
            progress.UnpackGear(id);
        }
    }
}
