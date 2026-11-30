using System.Collections.Generic;
using Dandelion.Expedition;

namespace Dandelion.Campaign
{
    public static class CampaignRules
    {
        public const int CraftParts = 2;
        public const int RetainCloth = 3;
        public const int RetainCredits = 10;
        public const int PocketCredits = 10;
        public const int TrapPocketParts = 2;
        public const int SupplyPocketCloth = 3;

        public static int GrowthCost(int rank) => 8 + rank * 4;
        public static int PackCost(int capacity) => capacity - 3;
        private static (int Common, int Uncommon) CraftOdds(bool extra) => extra ? (45, 35) : (60, 30);

        public static string Odds(bool extra)
        {
            var (common, uncommon) = CraftOdds(extra);
            return $"{common}% common / {uncommon}% uncommon / {100 - common - uncommon}% rare";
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
            if (!string.IsNullOrEmpty(id) && progress.spareId == id)
                progress.spareId = null;
            return true;
        }

        public static bool SelectSpare(CampaignProgress progress, string id)
        {
            if (progress.HasDispatch || (!string.IsNullOrEmpty(id) &&
                (progress.FindGear(id) == null || id == progress.weaponId || id == progress.armorId || id == progress.charmId)))
                return false;
            progress.spareId = id;
            return true;
        }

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
            int cost = gear.level + 1;
            int premiumDelta = gear.insured ? gear.PremiumAt(cost) - gear.Premium : 0;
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
                progress.parts += 1 + (int)gear.rarity + gear.level;
            else
                progress.credits += gear.SalePrice;
            RemoveGear(progress, id);
            return true;
        }

        public static bool Craft(CampaignProgress progress, GearKind kind, bool extra)
        {
            if (progress.HasDispatch || kind is not (GearKind.ServiceTool or GearKind.SalvageTool or GearKind.WorkVest or
                GearKind.HeatApron or GearKind.CrewBadge or GearKind.LinkCharm) ||
                progress.parts < CraftParts || (extra && progress.specimens == 0))
                return false;
            progress.parts -= CraftParts;
            if (extra)
                progress.specimens--;
            int roll = DeterministicRoll.Next(ref progress.craftRandom, 100);
            progress.warehouse.Add(progress.CreateGear(kind, ResolveRarity(roll, extra)));
            return true;
        }

        public static bool Train(CampaignProgress progress, bool attack)
        {
            int rank = attack ? progress.attackRank : progress.healthRank;
            if (progress.HasDispatch || rank >= 3 || progress.experience < GrowthCost(rank))
                return false;
            progress.experience -= GrowthCost(rank);
            if (attack) progress.attackRank++;
            else progress.healthRank++;
            return true;
        }

        public static bool Expand(CampaignProgress progress)
        {
            int cost = PackCost(progress.packCapacity);
            if (progress.HasDispatch || progress.packCapacity >= 12 || progress.cloth < cost)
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
            CargoDistrict.Trial or CargoDistrict.Receiving => null,
            CargoDistrict.LiveHolding when progress.HasCleared(CargoDistrict.Receiving) => null,
            CargoDistrict.Equipment when progress.HasCleared(CargoDistrict.LiveHolding) => null,
            CargoDistrict.AfterHours when progress.evacuatedWithBossTool => null,
            CargoDistrict.LiveHolding => "Evacuate from General receiving.",
            CargoDistrict.Equipment => "Evacuate from Live holding.",
            CargoDistrict.AfterHours => "Evacuate from Live holding with the giant shawarma's salvage tool.",
            _ => "Unavailable district."
        };

        public static void Settle(CampaignProgress progress, ExpeditionState state)
        {
            var returned = new HashSet<string>();
            var claims = new HashSet<string>();
            var retained = state.loadout.retained;
            bool evacuated = state.result == ExpeditionResult.Evacuated;
            if (evacuated)
            {
                foreach (Gear gear in state.loadout.AllGear())
                    ReturnGear(progress, gear, returned);
                foreach (CargoStack stack in state.loadout.pack)
                    DepositMaterial(progress, stack);
                progress.credits += state.vouchers / 2;
                progress.clearCount++;
                if (state.district != CargoDistrict.Trial)
                    progress.clearedDistricts |= 1 << (int)state.district;
                progress.evacuatedWithBossTool |= state.district == CargoDistrict.LiveHolding && state.bossToolTaken &&
                    returned.Contains(state.dispatchId + "-salvage");
            }
            if (retained != null)
            {
                if (retained.gear != null) ReturnGear(progress, retained.gear, returned);
                else DepositMaterial(progress, retained);
            }

            int lost = 0;
            foreach (string id in progress.dispatchedGear)
            {
                if (returned.Contains(id))
                    continue;
                Gear gear = progress.FindGear(id);
                if (!evacuated && gear.insured)
                {
                    gear.insured = false;
                    claims.Add(id);
                }
                else
                {
                    RemoveGear(progress, id);
                    lost++;
                }
            }

            progress.experience += state.experience;
            progress.bossUnlocked |= state.bossDefeated;
            progress.activeCheckpoint = null;
            progress.dispatchedGear.Clear();
            progress.settledDispatch = state.dispatchId;
            progress.settlementSummary = evacuated
                ? $"Evacuated · +{state.experience} XP · +{state.vouchers / 2} credits · cargo deposited"
                : $"Shift lost · +{state.experience} XP · {claims.Count} claims · {lost} gear lost" +
                    (retained == null ? "" : $" · retained {retained.Label}");
        }

        private static void ReturnGear(CampaignProgress progress, Gear gear, HashSet<string> handled)
        {
            if (handled.Add(gear.id) && progress.FindGear(gear.id) == null)
                progress.warehouse.Add(gear);
        }

        private static void DepositMaterial(CampaignProgress progress, CargoStack stack)
        {
            switch (stack.kind)
            {
                case CargoKind.Cloth: progress.cloth += stack.quantity; break;
                case CargoKind.Parts: progress.parts += stack.quantity; break;
                case CargoKind.Specimen: progress.specimens += stack.quantity; break;
                case CargoKind.Strap: progress.straps += stack.quantity; break;
                case CargoKind.HeatCloth: progress.heatCloth += stack.quantity; break;
                case CargoKind.Spring: progress.springs += stack.quantity; break;
            }
        }

        private static void RemoveGear(CampaignProgress progress, string id)
        {
            progress.warehouse.RemoveAll(item => item.id == id);
            if (progress.weaponId == id) progress.weaponId = null;
            if (progress.armorId == id) progress.armorId = null;
            if (progress.charmId == id) progress.charmId = null;
            if (progress.spareId == id) progress.spareId = null;
        }
    }
}
