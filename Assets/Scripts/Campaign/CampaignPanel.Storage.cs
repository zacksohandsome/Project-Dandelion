using System;
using System.Collections.Generic;
using System.Linq;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private ItemListView draftPackList;
        [SerializeField] private Button[] equippedButtons;
        [SerializeField] private Image[] equippedIcons;
        [SerializeField] private ScrollRect warehouseDetailsScroll;
        [SerializeField] private Text warehouseDetailsText;
        private enum InventorySource { Warehouse, Backpack, Equipped, TrapPocket, SupplyPocket, Retained }

        private static readonly (InventorySource Source, FieldCargoSlot Slot, string Label)[] PocketRows =
        {
            (InventorySource.TrapPocket, FieldCargoSlot.TrapPocket, "Trap pocket"),
            (InventorySource.SupplyPocket, FieldCargoSlot.SupplyPocket, "Supply pocket"),
            (InventorySource.Retained, FieldCargoSlot.Retained, "Retained")
        };
        private readonly struct InventorySelection
        {
            public readonly InventorySource Source;
            public readonly string GearId;
            public readonly CargoKind? Cargo;
            public readonly bool IsMaterial;

            public InventorySelection(InventorySource source, string gearId, CargoKind? cargo, bool isMaterial)
            {
                Source = source;
                GearId = gearId;
                Cargo = cargo;
                IsMaterial = isMaterial;
            }
        }
        private InventorySelection? inventorySelection;
        private bool storageScrollSaved;
        private float savedStockScroll;
        private float savedDraftScroll;

        private void BindEquippedButtons()
        {
            if (equippedButtons == null)
                return;
            for (int i = 0; i < equippedButtons.Length; i++)
            {
                GearSlot slot = (GearSlot)i;
                equippedButtons[i].onClick.AddListener(() => ChooseInventory(
                    new InventorySelection(InventorySource.Equipped, CampaignRules.EquippedId(progress, slot), null, false)));
            }
        }

        private void RefreshStorageSurfaces()
        {
            if (warehouseDetailsScroll != null)
                warehouseDetailsScroll.gameObject.SetActive(false);
            if (draftPackList == null)
                return;
            bool shown = page == Page.Warehouse && progress != null;
            if (!shown)
            {
                if (draftPackList.gameObject.activeSelf)
                {
                    savedStockScroll = itemList.ScrollPosition;
                    savedDraftScroll = draftPackList.ScrollPosition;
                    storageScrollSaved = true;
                }
                draftPackList.Hide();
            }
            foreach (Button button in equippedButtons)
                button.gameObject.SetActive(shown);
        }

        private bool ShowWarehouseDetails(string summary)
        {
            if (page != Page.Warehouse || warehouseDetailsScroll == null || warehouseDetailsText == null)
                return false;
            warehouseDetailsText.text = GameText.Ui(summary);
            warehouseDetailsScroll.gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(warehouseDetailsScroll.content);
            warehouseDetailsScroll.StopMovement();
            warehouseDetailsScroll.verticalNormalizedPosition = 1f;
            return true;
        }

        private void RenderStorage()
        {
            ItemCatalog catalog = ItemCatalog.Current;
            var stock = new List<InventorySelection>();
            var pack = new List<InventorySelection>();
            foreach (Gear gear in progress.warehouse)
            {
                if (IsEquipped(gear))
                    continue;
                if (progress.GearRetained(gear.id))
                    pack.Add(new InventorySelection(InventorySource.Retained, gear.id, null, false));
                else if (progress.GearPacked(gear.id))
                    pack.Add(new InventorySelection(InventorySource.Backpack, gear.id, null, false));
                else if (stockFilter is StockFilter.All or StockFilter.Gear)
                    stock.Add(new InventorySelection(InventorySource.Warehouse, gear.id, null, false));
            }
            foreach (CargoKind kind in Enum.GetValues(typeof(CargoKind)))
            {
                if (!CampaignSupplyStorage.IsSupply(kind))
                    continue;
                if (CampaignSupplyStorage.Count(progress.PackedSupplies, kind) > 0)
                    pack.Add(new InventorySelection(InventorySource.Backpack, null, kind, false));
                if ((stockFilter is StockFilter.All or StockFilter.Supplies) && CampaignSupplyStorage.Count(progress.StoredSupplies, kind) > 0)
                    stock.Add(new InventorySelection(InventorySource.Warehouse, null, kind, false));
            }
            foreach (var pocket in PocketRows)
                if (CampaignSupplyStorage.Pocket(progress, pocket.Slot) is CargoStack supply)
                    pack.Add(new InventorySelection(pocket.Source, null, supply.kind, false));
            if (stockFilter is StockFilter.All or StockFilter.Materials)
                foreach (var entry in StoredMaterials())
                    if (entry.Quantity > 0)
                        stock.Add(new InventorySelection(InventorySource.Warehouse, null, entry.Kind, true));
            var equipped = new List<InventorySelection>();
            for (int i = 0; i < equippedButtons.Length; i++)
            {
                GearSlot slot = (GearSlot)i;
                Gear gear = progress.FindGear(CampaignRules.EquippedId(progress, slot));
                if (gear != null)
                    equipped.Add(new InventorySelection(InventorySource.Equipped, gear.id, null, false));
                equippedButtons[i].interactable = gear != null;
                equippedButtons[i].GetComponentInChildren<Text>().text = GameText.Ui(slot.ToString()) + " · " + (gear?.Label ?? GameText.Ui("Empty"));
                ItemCatalog.ShowIcon(equippedIcons[i], gear == null ? null : catalog.Icon(gear.kind));
            }
            if (!inventorySelection.HasValue || (!stock.Contains(inventorySelection.Value) &&
                !pack.Contains(inventorySelection.Value) && !equipped.Contains(inventorySelection.Value)))
                inventorySelection = stock.Concat(pack).Concat(equipped).Select(row => (InventorySelection?)row).FirstOrDefault();

            ShowInventoryList(itemList, stock, GameText.Get("warehouse.entryCount", "Warehouse · {0} entries", stock.Count));
            ShowInventoryList(draftPackList, pack, DraftPackLabel());
            if (storageScrollSaved)
            {
                itemList.ScrollPosition = savedStockScroll;
                draftPackList.ScrollPosition = savedDraftScroll;
                storageScrollSaved = false;
            }
            if (inventorySelection is not InventorySelection chosen)
            {
                Show("Warehouse", GameText.Get("warehouse.emptyCategory", "Nothing in this category."), Back());
                return;
            }
            if (chosen.GearId != null)
                RenderStorageGear(chosen, progress.FindGear(chosen.GearId));
            else if (chosen.IsMaterial)
                Show("Warehouse", CargoStack.MaterialName(chosen.Cargo.Value) + " ×" + StoredQuantity(chosen.Cargo.Value) +
                    "\n\n" + ItemCatalog.Description(chosen.Cargo.Value), Back());
            else
                RenderStorageSupply(chosen);
        }

        private void ShowInventoryList(ItemListView view, List<InventorySelection> items, string header)
        {
            var rows = items.Select(entry =>
            {
                ItemCatalog catalog = ItemCatalog.Current;
                if (entry.GearId != null)
                {
                    Gear gear = progress.FindGear(entry.GearId);
                    string gearNote = GameText.Ui(entry.Source == InventorySource.Retained ? "Retained" : gear.Slot.ToString());
                    return new ItemListView.Entry(gear.Label, gearNote, catalog.Icon(gear.kind));
                }
                CargoKind kind = entry.Cargo.Value;
                if (TryGetPocket(entry.Source, out FieldCargoSlot slot, out string pocketLabel))
                {
                    CargoStack stack = CampaignSupplyStorage.Pocket(progress, slot);
                    return new ItemListView.Entry(stack.Label, pocketLabel, catalog.Icon(kind));
                }
                int amount = entry.IsMaterial ? StoredQuantity(kind) : CampaignSupplyStorage.Count(
                    entry.Source == InventorySource.Backpack ? progress.PackedSupplies : progress.StoredSupplies, kind);
                return new ItemListView.Entry(CargoStack.MaterialName(kind) + $" ×{amount}", "", catalog.Icon(kind));
            }).ToArray();
            int index = inventorySelection.HasValue ? items.IndexOf(inventorySelection.Value) : -1;
            view.Show(header, rows, index, selectedIndex => ChooseInventory(items[selectedIndex]), true);
        }

        private static bool TryGetPocket(InventorySource source, out FieldCargoSlot slot, out string label)
        {
            foreach (var pocket in PocketRows)
            {
                if (pocket.Source != source)
                    continue;
                slot = pocket.Slot;
                label = GameText.Ui(pocket.Label);
                return true;
            }
            slot = default;
            label = null;
            return false;
        }

        private void ChooseInventory(InventorySelection item)
        {
            if (inventorySelection.HasValue && inventorySelection.Value.Equals(item))
                return;
            inventorySelection = item;
            transferQuantity = 1;
            Render();
        }

        private void RenderStorageGear(InventorySelection entry, Gear gear)
        {
            const string saved = "Loadout updated.";
            bool room = progress.DraftPackUsed < progress.packCapacity;
            string info = GearDetails(gear, includeWarehousePosition: false);
            if (entry.Source == InventorySource.Equipped)
            {
                if (!room)
                    info += "\n" + GameText.Get("warehouse.packFull", "The expedition pack is full.");
                var unequipPack = new Command(GameText.Get("warehouse.unequipPack", "Unequip to backpack"),
                    () => Apply(p => CampaignRules.UnequipStoredGear(p, gear.Slot, true), saved), room);
                var unequipStock = new Command(GameText.Get("warehouse.unequipStock", "Unequip to warehouse"),
                    () => Apply(p => CampaignRules.UnequipStoredGear(p, gear.Slot, false), saved));
                if (gear.Slot == GearSlot.Weapon && warehouseAttackDirection == null)
                    Show("Warehouse", info, unequipPack, unequipStock, AttackPreviewCommand(), Back());
                else
                    Show("Warehouse", info, unequipPack, unequipStock, Back());
                ShowWarehouseAttack(gear);
                return;
            }
            bool fromRetained = entry.Source == InventorySource.Retained;
            bool fromPack = entry.Source == InventorySource.Backpack || fromRetained;
            Gear prior = progress.FindGear(CampaignRules.EquippedId(progress, gear.Slot));
            if (prior != null)
                info += "\n" + (fromRetained
                    ? GameText.Get("warehouse.equipSwapRetained", "When you press Equip, your equipped {0} will move to the retained slot.", prior.Label)
                    : GameText.Get(fromPack ? "warehouse.equipSwapPack" : "warehouse.equipSwapStock",
                        fromPack ? "When you press Equip, your equipped {0} will move to the backpack."
                            : "When you press Equip, your equipped {0} will return to the warehouse.", prior.Label));
            var actions = new List<Command>
            {
                new(GameText.Get(fromPack ? "warehouse.unpackGear" : "warehouse.packGear",
                    fromPack ? "Put back in warehouse" : "Put in expedition pack"),
                    () => Apply(p => CampaignRules.PackGear(p, gear.id, !fromPack), saved), fromPack || room),
                new("Equip", () => Apply(p => CampaignRules.EquipStoredGear(p, gear.id, fromPack), saved)),
            };
            if (gear.kind != GearKind.BasicTool)
            {
                actions.Add(new Command("Sell", () => Confirm(GameText.Get("warehouse.sell", "Sell {0} for {1} Zenn?", gear.Label, gear.SalePrice),
                    () => Apply(p => CampaignRules.Trade(p, gear.id, false), "Gear sold.", Page.Warehouse))));
                actions.Add(new Command("Dismantle", () => Confirm(GameText.Get("warehouse.dismantle", "Dismantle {0} for {1} parts?", gear.Label, gear.DismantleYield),
                    () => Apply(p => CampaignRules.Trade(p, gear.id, true), "Parts recovered.", Page.Warehouse))));
            }
            actions.Add(Back());
            Show("Warehouse", info, actions.ToArray());
            ShowWarehouseAttack(gear);
        }

        private void RenderStorageSupply(InventorySelection entry)
        {
            CargoKind kind = entry.Cargo.Value;
            if (TryGetPocket(entry.Source, out FieldCargoSlot slot, out string pocketLabel))
            {
                CargoStack stack = CampaignSupplyStorage.Pocket(progress, slot);
                Show("Warehouse", stack.Label + " · " + pocketLabel + "\n\n" + ItemCatalog.Description(kind),
                    new Command(GameText.Get("warehouse.unpackGear", "Put back in warehouse"),
                        () => Apply(p => CampaignSupplyStorage.StorePocket(p, slot, kind), "Loadout updated.")), Back());
                return;
            }
            bool toPack = entry.Source == InventorySource.Warehouse;
            int stock = CampaignSupplyStorage.Count(toPack ? progress.StoredSupplies : progress.PackedSupplies, kind);
            int amount = Mathf.Clamp(transferQuantity, 1, stock);
            string name = CargoStack.MaterialName(kind);
            var actions = new List<Command>
            {
                new Command(GameText.Get(toPack ? "warehouse.packQuantity" : "warehouse.storeQuantity", toPack ? "Pack {0}" : "Store {0}", amount),
                    () => Apply(p => CampaignSupplyStorage.Move(p, kind, amount, toPack),
                        GameText.Get(toPack ? "warehouse.movedPack" : "warehouse.movedStock",
                            toPack ? "Moved {0} ×{1} to the backpack." : "Moved {0} ×{1} to the warehouse.", name, amount)),
                    CampaignSupplyStorage.CanMove(progress, kind, amount, toPack)),
                new Command(GameText.Get("warehouse.less", "− Quantity"), () => ChangeTransferQuantity(amount - 1), amount > 1),
                new Command(GameText.Get("warehouse.more", "+ Quantity"), () => ChangeTransferQuantity(amount + 1), amount < stock),
            };
            foreach (bool dismantle in new[] { false, true })
            {
                long reward = CampaignSupplyStorage.TradeReturn(kind, amount, dismantle);
                if (reward <= 0)
                    continue;
                string source = GameText.Get(toPack ? "shop.destStock" : "shop.destPack", toPack ? "warehouse" : "expedition backpack");
                string label = dismantle ? GameText.Get("warehouse.dismantleSupply", "Dismantle · +{0} parts", reward) :
                    GameText.Get("warehouse.sellSupply", "Sell · +{0} Zenn", reward);
                string question = dismantle
                    ? GameText.Get("warehouse.confirmDismantleSupply", "Dismantle {0} ×{1} from {2} for {3} parts?", name, amount, source, reward)
                    : GameText.Get("warehouse.confirmSellSupply", "Sell {0} ×{1} from {2} for {3} Zenn?", name, amount, source, reward);
                actions.Add(new Command(label, () => Confirm(question,
                    () => Apply(p => CampaignSupplyStorage.Trade(p, kind, amount, !toPack, dismantle),
                        dismantle ? "Parts recovered." : GameText.Get("warehouse.supplySold", "Supplies sold."), Page.Warehouse))));
            }
            actions.Add(Back());
            Show("Warehouse", name + " ×" + stock + " · " + GameText.Get("warehouse.actionQuantity", "Selected quantity · {0}", amount) +
                "\n\n" + ItemCatalog.Description(kind),
                actions.ToArray());
        }
    }
}
