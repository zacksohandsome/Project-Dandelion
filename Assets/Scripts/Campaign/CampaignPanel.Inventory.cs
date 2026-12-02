using System.Collections.Generic;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private ItemListView itemList;
        [SerializeField] private RectTransform warehouseFilterBar;
        [SerializeField] private Button[] warehouseFilterButtons;
        [SerializeField] private Text[] warehouseFilterLabels;
        private enum StockFilter { All, Gear, Supplies, Materials }
        private StockFilter stockFilter;
        private CargoKind? warehouseMaterial;
        private CargoKind? warehouseSupply;
        private int transferQuantity = 1;
        private float stockListTop;
        private float stockDetailsTop;

        private static readonly (string Key, string English)[] StockFilters =
        {
            ("warehouse.all", "All"), ("warehouse.gear", "Equipment"),
            ("warehouse.supplies", "Items"), ("warehouse.materials", "Materials"),
        };

        private bool ShowsItemList => !title && progress != null && itemList != null &&
            page is Page.Warehouse or Page.Insurance or Page.WorkshopBlueprints or Page.WorkshopUpgrade or Page.AbandonConfirm or Page.Shop;

        private string GearPlacement(Gear gear) => IsEquipped(gear) ? GameText.Ui("Equipped") :
            GameText.Get(progress.GearPacked(gear.id) ? "warehouse.packed" : "warehouse.inStorage",
                progress.GearPacked(gear.id) ? "In the expedition pack" : "In the warehouse");

        private (CargoKind Kind, int Quantity)[] StoredMaterials() => new[]
        {
            (CargoKind.Cloth, progress.cloth), (CargoKind.Parts, progress.parts), (CargoKind.Specimen, progress.specimens),
            (CargoKind.Strap, progress.straps), (CargoKind.HeatCloth, progress.heatCloth), (CargoKind.Spring, progress.springs)
        };

        private int StoredQuantity(CargoKind kind)
        {
            foreach (var material in StoredMaterials())
                if (material.Kind == kind)
                    return material.Quantity;
            return 0;
        }

        private void BindWarehouseFilters()
        {
            if (warehouseFilterBar == null)
                return;
            stockListTop = ((RectTransform)itemList.transform).offsetMax.y;
            stockDetailsTop = details.rectTransform.offsetMax.y;
            for (int index = 0; index < StockFilters.Length; index++)
            {
                StockFilter filter = (StockFilter)index;
                warehouseFilterButtons[index].onClick.AddListener(() =>
                {
                    stockFilter = filter;
                    warehouseSupply = null;
                    warehouseMaterial = null;
                    inventorySelection = null;
                    Render();
                });
            }
        }

        private void RenderWarehouseFilters()
        {
            if (warehouseFilterBar == null)
                return;
            bool visible = page == Page.Warehouse && progress != null;
            warehouseFilterBar.gameObject.SetActive(visible);
            var inventoryRect = (RectTransform)itemList.transform;
            Vector2 listTop = inventoryRect.offsetMax;
            listTop.y = visible ? warehouseFilterBar.offsetMin.y - 8f : stockListTop;
            inventoryRect.offsetMax = listTop;
            Vector2 detailTop = details.rectTransform.offsetMax;
            detailTop.y = visible ? warehouseFilterBar.offsetMin.y - 12f : stockDetailsTop;
            details.rectTransform.offsetMax = detailTop;
            for (int index = 0; index < StockFilters.Length; index++)
            {
                var filter = StockFilters[index];
                string label = GameText.Get(filter.Key, filter.English);
                warehouseFilterLabels[index].text = stockFilter == (StockFilter)index ? $"<b>▸ {label}</b>" : label;
            }
        }

        private void RenderStoredItems(bool includeMaterials)
        {
            if (!ShowsItemList)
                return;

            ItemCatalog catalog = ItemCatalog.Current;
            var rows = new List<ItemListView.Entry>();
            var identities = new List<(int Gear, CargoKind? Supply, CargoKind? Material)>();
            int row = -1;
            bool Show(StockFilter category) => !includeMaterials || stockFilter == StockFilter.All || stockFilter == category;
            for (int i = 0; Show(StockFilter.Gear) && i < progress.warehouse.Count; i++)
            {
                Gear item = progress.warehouse[i];
                if (i == selected && (!includeMaterials || (!warehouseSupply.HasValue && !warehouseMaterial.HasValue)))
                    row = rows.Count;
                string note = GearPlacement(item) + (item.insured ? " · " + GameText.Ui("Insured") : "");
                rows.Add(new ItemListView.Entry(item.Label, note, catalog == null ? null : catalog.Icon(item.kind)));
                identities.Add((i, null, null));
            }
            if (includeMaterials && Show(StockFilter.Supplies))
            {
                foreach (CargoKind kind in System.Enum.GetValues(typeof(CargoKind)))
                {
                    if (!CampaignSupplyStorage.IsSupply(kind))
                        continue;
                    int stored = CampaignSupplyStorage.Count(progress.StoredSupplies, kind);
                    int packed = CampaignSupplyStorage.Count(progress.PackedSupplies, kind);
                    if (stored + packed == 0)
                        continue;
                    if (warehouseSupply == kind)
                        row = rows.Count;
                    identities.Add((-1, kind, null));
                    rows.Add(new ItemListView.Entry(CargoStack.MaterialName(kind),
                        GameText.Get("warehouse.supplyAmounts", "Warehouse {0} · packed {1}", stored, packed), catalog.Icon(kind)));
                }
            }
            if (includeMaterials && Show(StockFilter.Materials))
            {
                foreach (var material in StoredMaterials())
                {
                    if (material.Quantity == 0)
                        continue;
                    if (warehouseMaterial == material.Kind)
                        row = rows.Count;
                    identities.Add((-1, null, material.Kind));
                    rows.Add(new ItemListView.Entry(CargoStack.MaterialName(material.Kind) + $" ×{material.Quantity}",
                        GameText.Ui("Material"), catalog == null ? null : catalog.Icon(material.Kind)));
                }
            }
            string header = includeMaterials ? GameText.Get("warehouse.entryCount", "Warehouse · {0} entries", rows.Count) :
                GameText.Get("inventory.gearCount", "Equipment · {0}", rows.Count);
            if (row < 0 && rows.Count > 0)
            {
                row = 0;
                SetStockSelection(identities[0]);
            }
            itemList.Show(header, rows, row, index =>
            {
                var identity = identities[index];
                if ((!includeMaterials || (identity.Supply == warehouseSupply && identity.Material == warehouseMaterial)) &&
                    (identity.Gear < 0 || identity.Gear == selected))
                    return;
                SetStockSelection(identity);
                Render();
            }, true);
        }

        private void SetStockSelection((int Gear, CargoKind? Supply, CargoKind? Material) identity)
        {
            if (page == Page.Warehouse)
            {
                warehouseSupply = identity.Supply;
                warehouseMaterial = identity.Material;
                transferQuantity = 1;
            }
            if (identity.Gear >= 0)
                selected = identity.Gear;
        }
    }
}
