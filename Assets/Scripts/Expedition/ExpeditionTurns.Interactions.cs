using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum ExpeditionInteraction { FieldSupply, SalvageReward, Vouchers, Cloth, RegionalCargo, EncounterLoot, Trade, Researcher, GroundCargo, HeavyPress, Departure }

    public sealed partial class ExpeditionTurns
    {
        private DistrictShop ShopSettings =>
            State.layoutRevision == 2 && State.generatedLayout[State.floor].shop is { enabled: true } shop ? shop : null;
        public int ShopSelection { get; set; }
        public int ShopStockCount => 1 + (ShopSettings?.additionalStock?.Length ?? 0);

        public RegionalSupply SupplyAt(int index)
        {
            if (ShopSettings is not DistrictShop shop)
                return System.Array.Find(FieldBalance.regionalSupplies, supply => supply.district == State.district);
            if (index > 0 && index < ShopStockCount)
                return shop.additionalStock[index - 1];
            return new RegionalSupply { district = State.district, item = shop.item, quantity = shop.quantity, voucherCost = shop.voucherPrice };
        }

        public RegionalSupply SupplyStock => SupplyAt(ShopSelection);

        // 舊版出勤會把店員編號存進樓層資料。只解析舊的共用店員編號，保留該趟的商品與價格。
        public ServiceRole ShopAttendant
        {
            get
            {
                CargoDistrict district = State.district;
                ServiceRole regional = district switch
                {
                    CargoDistrict.LiveHolding => ServiceRole.AnimalHandler,
                    CargoDistrict.Equipment => ServiceRole.MaintenanceTechnician,
                    CargoDistrict.ColdChain => ServiceRole.ColdChainShopkeeper,
                    CargoDistrict.AnomalyArchive => ServiceRole.AnomalyArchiveShopkeeper,
                    _ => ServiceRole.Warehouse
                };
                ServiceRole? configured = ShopSettings?.attendant;
                if (configured == ServiceRole.Shop && district is (CargoDistrict.ColdChain or CargoDistrict.AnomalyArchive))
                    return regional;
                return configured ?? regional;
            }
        }

        public int SupplyVoucherCost => ShopSettings != null || SupplyStock.quantity > 0
            ? SupplyStock.voucherCost : FieldBalance.supplyVoucherCost;

        private int SupplyRecovery => ShopSettings?.recovery ?? FieldBalance.supplyRecovery;

        public string SupplyName
        {
            get
            {
                RegionalSupply stock = SupplyStock;
                return stock.quantity > 0 ? $"{CargoStack.MaterialName(stock.item)} ×{stock.quantity}" :
                    GameText.Get("supply.firstAid", "First aid");
            }
        }

        public string SupplyDescription
        {
            get
            {
                RegionalSupply stock = SupplyStock;
                return stock.quantity > 0 ? ItemEffectText.Describe(ItemCatalog.Current.Effects(stock.item)) :
                    GameText.Get("supply.healsNow", "Restores up to {0} HP immediately.", SupplyRecovery);
            }
        }

        private int ClothPickupQuantity => ItemCatalog.Current.PickupQuantity(CargoKind.Cloth);
        private int VoucherPickupQuantity => FieldBalance.vouchersPerPickup + (CharmBalance?.extraVouchers ?? 0);

        public bool CanTalkToResearcher => Board.Researcher == State.player;
        private bool AtExit => State.result == ExpeditionResult.Exploring && State.health > 0 && State.player == Board.Exit;
        public bool CanUseExit => !isOrientation && AtExit;

        public string TrialClaimBlock => State.sampleClaimed || State.floors.Any(floor => floor.trialTaken)
            ? GameText.Get("service.sampleClaimed", "The researcher has already given you a sample on this visit.")
            : State.hasTrialDrink
                ? GameText.Get("service.sampleCarried", "You are already carrying a sample. Use or put it down before taking another.")
                : null;

        public IEnumerable<ExpeditionInteraction> AvailableInteractions()
        {
            foreach (ExpeditionInteraction interaction in GroundLootAt(State.player).Select(offer => offer.Kind).Distinct())
                yield return interaction;
            if (Board.Shop == State.player)
                yield return ExpeditionInteraction.Trade;
            if (CanTalkToResearcher)
                yield return ExpeditionInteraction.Researcher;
            if (CanActivateHeavyPress)
                yield return ExpeditionInteraction.HeavyPress;
            if (CanUseExit)
                yield return ExpeditionInteraction.Departure;
        }

        public IEnumerable<FieldPickup> GroundLootAt(Vector2Int cell)
        {
            foreach (GroundCargo cargo in GroundItems)
                if (cargo.cell == cell && !Board.ReservesDropCell(cell))
                    yield return new FieldPickup(ExpeditionInteraction.GroundCargo, DropChange(cargo), cargo);
            if (Mechanisms != null)
            {
                if (FieldSupplyAt(cell) is CargoKind kind)
                    yield return MaterialPickup(ExpeditionInteraction.FieldSupply, kind);
            }
            if (BossReward == cell)
                yield return new FieldPickup(ExpeditionInteraction.SalvageReward, new ExpeditionItemChange(GearKind.SalvageTool));
            if (Board.Vouchers == cell)
            {
                if (!Current.voucherTaken)
                    yield return new FieldPickup(ExpeditionInteraction.Vouchers, default);
                else if (!Current.clothTaken && State.loadout != null)
                    yield return MaterialPickup(ExpeditionInteraction.Cloth, CargoKind.Cloth);
                if (State.loadout != null && State.district != CargoDistrict.Trial && !Current.specialtyTaken)
                    yield return MaterialPickup(ExpeditionInteraction.RegionalCargo, CargoDistricts.Specialty(State.district));
            }
            if (State.loadout == null)
                yield break;
            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (EnemyLootCell(enemy) != cell || !HasEnemyLoot(enemy) || Board.ReservesDropCell(cell))
                    continue;
                CargoKind kind = enemy.kind == EnemyKind.GiantShawarma ? CargoKind.Specimen : CargoKind.Parts;
                yield return MaterialPickup(ExpeditionInteraction.EncounterLoot, kind, enemy);
            }
        }

        public IEnumerable<Vector2Int> GroundLootCells()
        {
            var cells = new HashSet<Vector2Int>(GroundItems.Select(item => item.cell));
            foreach (EnemyProgress enemy in Current.enemies)
                if (HasEnemyLoot(enemy))
                    cells.Add(EnemyLootCell(enemy));
            foreach (Vector2Int? cell in new[] { Board.Vouchers, Board.TrapSupply, Board.PowderSupply, Board.DecoySupply, Board.RecoverySupply, BossReward })
                if (cell.HasValue)
                    cells.Add(cell.Value);
            return cells.Where(cell => GroundLootAt(cell).Any());
        }

        private static ExpeditionItemChange DropChange(GroundCargo cargo) => cargo.isFormula
            ? new ExpeditionItemChange(cargo.formula, 1)
            : cargo.stack.gear != null ? new ExpeditionItemChange(cargo.stack.gear.kind)
            : new ExpeditionItemChange(cargo.stack.kind, cargo.stack.quantity);

        private static FieldPickup MaterialPickup(ExpeditionInteraction source, CargoKind kind, EnemyProgress enemy = null) =>
            new(source, new ExpeditionItemChange(kind, ItemCatalog.Current.PickupQuantity(kind)), enemy: enemy);

        public readonly struct FieldPickup
        {
            public readonly ExpeditionInteraction Kind;
            public readonly ExpeditionItemChange Item;
            internal readonly GroundCargo Dropped;
            internal readonly EnemyProgress Enemy;

            public FieldPickup(ExpeditionInteraction kind, ExpeditionItemChange item, GroundCargo dropped = null, EnemyProgress enemy = null)
            {
                Kind = kind;
                Item = item;
                Dropped = dropped;
                Enemy = enemy;
            }
        }

        public string InteractionLabel(ExpeditionInteraction interaction) => GameText.Ui(interaction switch
        {
            ExpeditionInteraction.FieldSupply => "Collect field supply",
            ExpeditionInteraction.SalvageReward => "Recover salvage tool",
            ExpeditionInteraction.Vouchers => GameText.Get("field.collectVouchers", "Collect {0} vouchers", VoucherPickupQuantity),
            ExpeditionInteraction.Cloth => GameText.Get("field.collectCloth", "Pack {0} cloth", ClothPickupQuantity),
            ExpeditionInteraction.RegionalCargo => GameText.Get("field.packMaterial", "Pack {0}", CargoStack.MaterialName(CargoDistricts.Specialty(State.district)).ToLowerInvariant()),
            ExpeditionInteraction.EncounterLoot => "Pack encounter material",
            ExpeditionInteraction.GroundCargo => GameText.Get("field.collectGroundCargo", "Pick up ground cargo"),
            ExpeditionInteraction.HeavyPress => GameText.Get("field.activatePress", "Activate heavy press"),
            ExpeditionInteraction.Trade => GameText.Get("service.viewSupplies", "View supplies"),
            ExpeditionInteraction.Departure => State.OnFinalFloor
                ? GameText.Get("field.evacuateAction", "Evacuate") : GameText.Get("field.liftAction", "Take the freight lift"),
            _ => GameText.Get("service.talkResearcher", "Talk to researcher")
        });

        private bool CanAttemptInteraction(ExpeditionInteraction? selection, int pickupIndex)
        {
            if (pickupIndex < 0)
                return AvailableInteractions().Any(kind => selection.HasValue ? selection == kind : kind != ExpeditionInteraction.Departure);
            FieldPickup[] offers = GroundLootAt(State.player).ToArray();
            return pickupIndex < offers.Length && selection == offers[pickupIndex].Kind;
        }

        private bool Interact(ExpeditionInteraction? selection, int pickupIndex, (FieldCargoSlot Slot, int Index)? replacement)
        {
            if (pickupIndex >= 0)
            {
                FieldPickup[] offers = GroundLootAt(State.player).ToArray();
                if (pickupIndex >= offers.Length || !selection.HasValue || offers[pickupIndex].Kind != selection.Value)
                    return false;
                FieldPickup offer = offers[pickupIndex];
                return offer.Item.type is ExpeditionItemType.Material or ExpeditionItemType.Gear && State.loadout != null
                    ? CollectOfferedCargo(offer, replacement)
                    : offer.Kind == ExpeditionInteraction.GroundCargo ? CollectGroundCargo(offer.Dropped) : ExecuteInteraction(offer.Kind);
            }
            foreach (ExpeditionInteraction interaction in AvailableInteractions())
            {
                if (interaction == ExpeditionInteraction.Departure || (selection.HasValue && selection.Value != interaction))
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
            ExpeditionInteraction.Cloth => CollectCloth() ? ReportCloth() : NoCargoSpace(),
            ExpeditionInteraction.RegionalCargo => CollectRegionalCargo(),
            ExpeditionInteraction.EncounterLoot => CollectLoot(),
            ExpeditionInteraction.GroundCargo => CollectGroundCargo(),
            ExpeditionInteraction.Trade => BuySupplyPack(),
            ExpeditionInteraction.HeavyPress => HeavyPress(),
            ExpeditionInteraction.Researcher => AcceptTrial(),
            _ => false
        };

        private bool PickedUp(string summary, ExpeditionItemChange item = default, bool silent = false, JournalPhrase phrase = default)
        {
            Emit(RoomCue.PickUp, State.player, summary, silent: silent, item: item, phrase: phrase);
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
            return PickedUp("Recovered the giant shawarma's salvage tool.", new ExpeditionItemChange(GearKind.SalvageTool));
        }

        private bool CollectVouchers()
        {
            Current.voucherTaken = true;
            int quantity = VoucherPickupQuantity;
            State.vouchers += quantity;
            var phrase = new JournalPhrase(JournalPhraseKind.VouchersTaken, amount: quantity);
            Emit(RoomCue.PickUp, State.player, "", phrase: phrase);
            if (CollectCloth())
                return ReportCloth(silent: true);
            Message = phrase.Present("");
            return true;
        }

        private bool ReportCloth(bool silent = false) => PickedUp(GameText.Get("event.itemTaken", "Picked up {0} ×{1}",
            CargoStack.MaterialName(CargoKind.Cloth), ClothPickupQuantity), new ExpeditionItemChange(CargoKind.Cloth, ClothPickupQuantity), silent);

        private bool CollectRegionalCargo()
        {
            CargoKind cargo = CargoDistricts.Specialty(State.district);
            int quantity = ItemCatalog.Current.PickupQuantity(cargo);
            if (!State.loadout.AddMaterial(cargo, quantity))
                return NoCargoSpace();
            Current.specialtyTaken = true;
            return PickedUp(GameText.Get("event.itemTaken", "Picked up {0} ×{1}", CargoStack.MaterialName(cargo), quantity),
                new ExpeditionItemChange(cargo, quantity));
        }

        private bool HasEnemyLoot(EnemyProgress enemy) => State.loadout != null && enemy.health == 0 && !enemy.lootTaken &&
            (!Board.Enemies[enemy.placement].hardOnly || State.difficulty == ExpeditionDifficulty.Hard);

        private bool CollectLoot(EnemyProgress enemy = null)
        {
            enemy ??= Current.enemies.Find(entry => EnemyLootCell(entry) == State.player && HasEnemyLoot(entry) &&
                !Board.ReservesDropCell(State.player));
            if (enemy == null)
                return NoCargoSpace();
            CargoKind cargo = enemy.kind == EnemyKind.GiantShawarma ? CargoKind.Specimen : CargoKind.Parts;
            int quantity = ItemCatalog.Current.PickupQuantity(cargo);
            if (!State.loadout.AddMaterial(cargo, quantity))
                return NoCargoSpace();
            enemy.lootTaken = true;
            return PickedUp("Packed material from the encounter.", new ExpeditionItemChange(cargo, quantity));
        }

        private bool BuySupplyPack()
        {
            RegionalSupply stock = SupplyStock;
            int cost = SupplyVoucherCost;
            if (State.vouchers < cost)
            {
                Message = GameText.Get("field.supplyCost", "A supply pack costs {0} vouchers.", cost);
                return false;
            }

            if (stock.quantity > 0)
            {
                if (State.loadout == null || !State.loadout.AddMaterial(stock.item, stock.quantity))
                {
                    Message = GameText.Get("supply.packFull", "There is no room in the backpack for this order.");
                    return false;
                }
                State.vouchers -= cost;
                Current.tradedSupplies = true;
                return PickedUp(GameText.Get("supply.purchased", "Bought {0}.", SupplyName),
                    new ExpeditionItemChange(stock.item, stock.quantity));
            }

            if (State.health == State.HealthLimit)
            {
                Message = "Health is already full.";
                return false;
            }
            State.vouchers -= cost;
            Current.tradedSupplies = true;
            var phrase = new JournalPhrase(JournalPhraseKind.SupplyHealthRecovered, amount: Recover(SupplyRecovery));
            return PickedUp(phrase.Present(""), phrase: phrase);
        }

        public string TrialOffer => ResearchSamples.Describe(State.researchFormula);

        private bool AcceptTrial()
        {
            if (TrialClaimBlock is string reason)
            {
                Message = reason;
                return false;
            }
            Current.trialTaken = true;
            State.sampleClaimed = true;
            State.hasTrialDrink = true;
            return PickedUp(GameText.Get("field.trialCollected", "Trial drink acquired · {0}.", TrialOffer), new ExpeditionItemChange(State.researchFormula, 1));
        }
    }
}
