using System;
using System.Linq;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private Image districtPreview;
        [SerializeField] private Image districtMaterialIcon;
        [SerializeField] private Text districtMaterialLabel;
        [SerializeField] private Sprite[] districtArt;
        private CargoKind? shopSelection;
        private int shopQuantity = 1;

        private void ShowDistrictPreview()
        {
            if (districtPreview == null)
                return;
            int index = (int)district - 1;
            districtPreview.sprite = districtArt[index];
            CargoKind material = CargoDistricts.Specialty(district);
            ItemCatalog.ShowIcon(districtMaterialIcon, ItemCatalog.Current.Icon(material));
            districtMaterialLabel.text = GameText.Get("depot.districtCaption", "{0} · Regional cargo: {1}",
                CargoDistricts.Name(district), CargoStack.MaterialName(material));
        }

        private void PresentRecipeCards(GearKind kind)
        {
            if (ordinaryRecipe == null || boostedRecipe == null)
                return;
            bool preview = page == Page.WorkshopBlueprints;
            SetRecipeBounds((RectTransform)ordinaryRecipe.transform, preview ? .44f : 0f, preview ? .72f : .5f, preview ? 10f : 28f, -5f);
            SetRecipeBounds((RectTransform)boostedRecipe.transform, preview ? .72f : .5f, 1f, 5f, -28f);
            ItemCatalog.CraftRecipe definition = ItemCatalog.Current.Recipe(kind);
            ordinaryRecipe.Present(progress, definition, false);
            boostedRecipe.Present(progress, definition, true);
        }

        private static void SetRecipeBounds(RectTransform card, float left, float right, float paddingLeft, float paddingRight)
        {
            card.anchorMin = new Vector2(left, 0f);
            card.anchorMax = new Vector2(right, 0f);
            card.offsetMin = new Vector2(paddingLeft, 119f);
            card.offsetMax = new Vector2(paddingRight, 258f);
        }

        private void ApplyPageDetailsLayout()
        {
            var rect = details.rectTransform;
            bool split = page == Page.Departure && districtPreview != null || page is Page.Expansion or Page.Pockets && expansionCosts != null;
            rect.anchorMax = new Vector2(split ? .56f : 1f, 1f);
            if (page == Page.Departure)
            {
                rect.anchorMin = new Vector2(.025f, .42f);
                rect.anchorMax = new Vector2(.41f, .65f);
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                return;
            }
            if (page == Page.Service)
            {
                rect.anchorMin = new Vector2(.50f, .25f);
                rect.anchorMax = new Vector2(.96f, .40f);
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                return;
            }
            if (page != Page.Warehouse || draftPackList == null)
                return;
            rect.anchorMin = new Vector2(.51f, 1f);
            rect.offsetMin = new Vector2(7f, -166f);
            rect.offsetMax = new Vector2(-28f, -121f);
        }

        private void RenderShop()
        {
            ItemCatalog catalog = ItemCatalog.Current;
            CargoKind[] stock = ((CargoKind[])Enum.GetValues(typeof(CargoKind)))
                .Where(kind => CampaignSupplyStorage.IsSupply(kind) && catalog.ShopPrice(kind) > 0).ToArray();
            if (!shopSelection.HasValue || !stock.Contains(shopSelection.Value))
                shopSelection = stock.Length == 0 ? null : stock[0];
            var rows = stock.Select(kind => new ItemListView.Entry(CargoStack.MaterialName(kind),
                GameText.Get("shop.unitPrice", "{0} Zenn", catalog.ShopPrice(kind)), catalog.Icon(kind), rightNote: true)).ToArray();
            itemList.Show(GameText.Get("shop.stock", "Supplies for sale"), rows, shopSelection.HasValue ? Array.IndexOf(stock, shopSelection.Value) : -1,
                index =>
                {
                    if (shopSelection == stock[index])
                        return;
                    shopSelection = stock[index];
                    shopQuantity = 1;
                    Render();
                }, true);
            if (shopSelection is not CargoKind item)
            {
                Show(GameText.Get("shop.title", "Supply shop"), GameText.Get("shop.empty", "No supplies are available."), Back());
                return;
            }
            int price = catalog.ShopPrice(item);
            long total = (long)price * shopQuantity;
            bool fits = CampaignSupplyStorage.PackRoom(progress, item) >= shopQuantity;
            string summary = CargoStack.MaterialName(item) + "\n\n" + ItemCatalog.Description(item) + "\n\n" +
                GameText.Get("shop.quantityTotal", "Quantity {0} · Total {1} Zenn", shopQuantity, total);
            if (!fits)
                summary += "\n" + GameText.Get("shop.redirect", "This order does not fit in the pack. Buy it into the warehouse.");
            Show(GameText.Get("shop.title", "Supply shop"), summary,
                new Command(GameText.Get("shop.buyPack", "Buy into backpack"), () => ConfirmPurchase(item, total, true), fits && total <= progress.credits),
                new Command(GameText.Get("shop.buyStock", "Buy into warehouse"), () => ConfirmPurchase(item, total, false), total <= progress.credits),
                new Command(GameText.Get("warehouse.less", "− Quantity"), () => { shopQuantity--; Render(); }, shopQuantity > 1),
                new Command(GameText.Get("warehouse.more", "+ Quantity"), () => { shopQuantity++; Render(); }, shopQuantity < CargoStack.MaximumStoredQuantity), Back());
        }

        private void ConfirmPurchase(CargoKind item, long total, bool toPack)
        {
            int quantity = shopQuantity;
            string destination = GameText.Get(toPack ? "shop.destPack" : "shop.destStock", toPack ? "expedition backpack" : "warehouse");
            Confirm(GameText.Get("shop.confirm", "Buy {0} ×{1} for {2} Zenn? Destination: {3}.",
                CargoStack.MaterialName(item), quantity, total, destination),
                () => Apply(p => CampaignSupplyStorage.Buy(p, item, quantity, toPack),
                    GameText.Get("shop.bought", "Purchase saved."), Page.Shop));
        }
    }
}
