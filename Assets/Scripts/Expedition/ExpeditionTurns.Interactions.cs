using System.Collections.Generic;
using Dandelion.Prototype;

namespace Dandelion.Expedition
{
    public enum ExpeditionInteraction { FieldSupply, SalvageReward, Vouchers, Cloth, RegionalCargo, EncounterLoot, Trade, Researcher }

    public sealed partial class ExpeditionTurns
    {
        public IEnumerable<ExpeditionInteraction> AvailableInteractions()
        {
            if (Mechanisms != null && MechanismPickupAtPlayer())
                yield return ExpeditionInteraction.FieldSupply;
            if (BossReward == State.player)
                yield return ExpeditionInteraction.SalvageReward;
            if (Board.Vouchers == State.player)
            {
                if (!Current.voucherTaken)
                    yield return ExpeditionInteraction.Vouchers;
                else if (!Current.clothTaken && State.loadout != null)
                    yield return ExpeditionInteraction.Cloth;
                if (State.loadout != null && State.district != CargoDistrict.Trial && !Current.specialtyTaken)
                    yield return ExpeditionInteraction.RegionalCargo;
            }
            if (AvailableLoot() != null)
                yield return ExpeditionInteraction.EncounterLoot;
            if (Near(Board.Shop))
                yield return ExpeditionInteraction.Trade;
            if (!Current.trialTaken && Near(Board.Researcher))
                yield return ExpeditionInteraction.Researcher;
        }

        public string InteractionLabel(ExpeditionInteraction interaction) => interaction switch
        {
            ExpeditionInteraction.FieldSupply => "Collect field supply",
            ExpeditionInteraction.SalvageReward => "Recover salvage tool",
            ExpeditionInteraction.Vouchers => "Collect 6 vouchers",
            ExpeditionInteraction.Cloth => "Pack 3 cloth",
            ExpeditionInteraction.RegionalCargo => $"Pack {CargoStack.MaterialName(CargoDistricts.Specialty(State.district)).ToLowerInvariant()}",
            ExpeditionInteraction.EncounterLoot => "Pack encounter material",
            ExpeditionInteraction.Trade => "Buy supply pack · 4 vouchers · +3 HP",
            _ => "Researcher · " + TrialOffer
        };

        private bool Interact(ExpeditionInteraction? selection)
        {
            foreach (ExpeditionInteraction interaction in AvailableInteractions())
            {
                if (selection.HasValue && selection.Value != interaction)
                    continue;
                if (ExecuteInteraction(interaction))
                    return true;
                if (selection.HasValue || interaction is not (ExpeditionInteraction.Cloth or ExpeditionInteraction.RegionalCargo))
                    return false;
            }
            if (string.IsNullOrEmpty(Message))
                Message = "Nothing to collect or trade here.";
            return false;
        }

        private bool ExecuteInteraction(ExpeditionInteraction interaction) => interaction switch
        {
            ExpeditionInteraction.FieldSupply => CollectMechanismPickup(),
            ExpeditionInteraction.SalvageReward => RecoverSalvage(),
            ExpeditionInteraction.Vouchers => CollectVouchers(),
            ExpeditionInteraction.Cloth => CollectCloth() ? PickedUp("Packed 3 cloth.") : NoCargoSpace(),
            ExpeditionInteraction.RegionalCargo => CollectRegionalCargo(),
            ExpeditionInteraction.EncounterLoot => CollectLoot(),
            ExpeditionInteraction.Trade => BuySupplyPack(),
            _ => AcceptTrial()
        };

        private bool PickedUp(string summary)
        {
            Emit(RoomCue.PickUp, State.player, summary);
            Message = summary;
            return true;
        }

        private bool NoCargoSpace()
        {
            Message = "The backpack is full.";
            return false;
        }

        private bool RecoverSalvage()
        {
            if (State.loadout != null && !State.loadout.AddGear(new Gear
            {
                id = State.dispatchId + "-salvage",
                kind = GearKind.SalvageTool,
                rarity = GearRarity.Uncommon
            }))
                return NoCargoSpace();
            State.bossToolTaken = true;
            return PickedUp("Recovered the giant shawarma's salvage tool.");
        }

        private bool CollectVouchers()
        {
            Current.voucherTaken = true;
            State.vouchers += 6;
            return PickedUp(CollectCloth() ? "Collected 6 vouchers and packed 3 cloth." : "Collected 6 supply vouchers.");
        }

        private bool CollectRegionalCargo()
        {
            CargoKind cargo = CargoDistricts.Specialty(State.district);
            if (!State.loadout.AddMaterial(cargo, 1))
                return NoCargoSpace();
            Current.specialtyTaken = true;
            return PickedUp($"Packed {CargoStack.MaterialName(cargo).ToLowerInvariant()}.");
        }

        private EnemyProgress AvailableLoot()
        {
            if (State.loadout == null)
                return null;
            return Current.enemies.Find(enemy => enemy.health == 0 && !enemy.lootTaken && enemy.position == State.player &&
                (!Board.Enemies[enemy.placement].hardOnly || State.difficulty == ExpeditionDifficulty.Hard));
        }

        private bool CollectLoot()
        {
            EnemyProgress enemy = AvailableLoot();
            if (enemy == null || !State.loadout.AddMaterial(enemy.kind == EnemyKind.GiantShawarma ? CargoKind.Specimen : CargoKind.Parts, 1))
                return NoCargoSpace();
            enemy.lootTaken = true;
            return PickedUp("Packed material from the encounter.");
        }

        private bool BuySupplyPack()
        {
            if (State.vouchers < 4 || State.health == State.HealthLimit)
            {
                Message = State.vouchers < 4 ? "A supply pack costs 4 vouchers." : "Health is already full.";
                return false;
            }
            State.vouchers -= 4;
            Current.tradedSupplies = true;
            Recover(3);
            return PickedUp("Bought and used a supply pack. Restored up to 3 HP.");
        }

        public string TrialOffer => ResearchSamples.Describe(State.researchFormula);

        private bool AcceptTrial()
        {
            Current.trialTaken = true;
            State.hasTrialDrink = true;
            return PickedUp($"Trial drink acquired · {TrialOffer}.");
        }
    }
}
