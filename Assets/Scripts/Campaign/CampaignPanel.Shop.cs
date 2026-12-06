using System;
using System.Linq;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private Image districtPreview;
        [SerializeField] private Image districtMaterialIcon;
        [SerializeField] private Text districtMaterialLabel;
        [SerializeField] private Sprite[] districtArt;
        [SerializeField] private Button previousDistrict;
        [SerializeField] private Button nextDistrict;
        [SerializeField] private GameObject districtNavigation;
        [SerializeField] private Text districtName;
        [SerializeField] private ScrollRect districtIntroScroll;
        [SerializeField] private Text districtIntroText;
        [SerializeField] private Button craftAttackPreviewButton;
        private CargoKind? shopSelection;
        private CargoKind? supplyRecipe;
        private Gear craftPreviewWeapon;
        private Vector2 craftDetailsSize;
        private int shopQuantity = 1;

        private void ShowDistrictPreview()
        {
            if (districtPreview == null)
                return;
            int index = CargoDistricts.MainlineIndex(district);
            districtPreview.sprite = index >= 0 && index < districtArt.Length ? districtArt[index] : null;
            if (districtPreview.sprite == null && DistrictDefinition.Load(district) is DistrictDefinition definition &&
                definition.ground is Tile tile)
                districtPreview.sprite = tile.sprite;
            districtPreview.enabled = districtPreview.sprite != null;
            SetDistrictArrow(previousDistrict, -1, "dispatch.previous", "Previous district");
            SetDistrictArrow(nextDistrict, 1, "dispatch.next", "Next district");
            CargoKind material = CargoDistricts.Specialty(district);
            ItemCatalog.ShowIcon(districtMaterialIcon, ItemCatalog.Current.Icon(material));
            districtMaterialLabel.text = GameText.Get("dispatch.regionalCargo", "Regional cargo: {0}", CargoStack.MaterialName(material));
        }

        private void SetDistrictArrow(Button button, int step, string key, string fallback)
        {
            if (button == null)
                return;
            button.interactable = CargoDistricts.AdjacentMainline(district, step).HasValue;
            Text label = button.GetComponentInChildren<Text>(true);
            label.text = GameText.Get(key, fallback);
        }

        // 切區與換語言只更新內容，正文長度不改變按鈕位置或字級。
        private void ShowDistrictIntroduction()
        {
            if (districtIntroText == null)
                return;
            districtName.text = CargoDistricts.Name(district);
            districtIntroText.text = GameText.Ui(difficulty.ToString()) + "\n\n" + DistrictIntroduction(district);
            LayoutRebuilder.ForceRebuildLayoutImmediate(districtIntroScroll.content);
            districtIntroScroll.StopMovement();
            districtIntroScroll.verticalNormalizedPosition = 1f;
        }

        private void ChangeDistrict(int step)
        {
            if (page != Page.Departure || CargoDistricts.AdjacentMainline(district, step) is not CargoDistrict target)
                return;
            district = target;
            Render();
        }

        private static string DistrictIntroduction(CargoDistrict district) => district switch
        {
            CargoDistrict.LiveHolding => GameText.Get("dispatch.liveIntroduction", "The four-legged chickens refuse to queue, and the shawarma refuses to stay on the rack. If you see the extra-large one, pretend you've just eaten."),
            CargoDistrict.Equipment => GameText.Get("dispatch.equipmentIntroduction", "The pallet tugs are still rushing orders, and the repair spiders are still rescuing coworkers. The sorting mainframe thinks reversing the conveyor counts as a repair."),
            CargoDistrict.ColdChain => GameText.Get("dispatch.coldIntroduction", "The seals refuse to return their life jackets, and the vending machines insist cold jokes belong in cold storage. Stand clear when the Freezer King opens its door. This warehouse has no low setting."),
            _ => GameText.Get("dispatch.anomalyIntroduction", "If a parcel has already signed your name, check that you're still here. If the returns cabinet returns your return, please don't argue procedure with the cabinet.")
        };

        private void PresentCraftCard(Sprite product, ItemCatalog.CraftRecipe recipe, bool boosted, bool gear)
        {
            if (supplyCraftIcon != null)
            {
                supplyCraftIcon.gameObject.SetActive(true);
                ItemCatalog.ShowIcon(supplyCraftIcon, product);
            }
            if (ordinaryRecipe == null)
                return;
            SetRecipeBounds((RectTransform)ordinaryRecipe.transform, .44f, 1f, 10f, -28f, ExpandedRecipeTop);
            ordinaryRecipe.gameObject.SetActive(true);
            if (gear)
                ordinaryRecipe.Present(progress, recipe, boosted, ToggleCraftRecipe);
            else
                ordinaryRecipe.PresentSupply(progress, recipe);
        }

        private void ToggleCraftRecipe()
        {
            boostedCraft = !boostedCraft;
            float scroll = itemList.ScrollPosition;
            RenderBlueprints();
            itemList.ScrollPosition = scroll;
        }

        // 從目前配方帶入成品與用料，確認前可開啟同一把武器的預覽。
        private void ConfirmRecipe(string product, ItemCatalog.CraftRecipe recipe, bool boosted, Action craft,
            Gear gear = null, string description = null)
        {
            string mode = GameText.Get(boosted ? "workshop.boostedRecipe" : "workshop.ordinaryRecipe",
                boosted ? "Boosted recipe" : "Ordinary recipe");
            string question = GameText.Get("workshop.confirmCurrentRecipe", "Craft {0} using {1}?", product, mode);
            string recipeDetails = gear == null ? description : CampaignRules.Odds(boosted);
            Confirm(question + "\n\n" + recipeDetails, craft, materials: recipe.Requirements(boosted).ToArray(),
                previewWeapon: gear);
        }

        private void ShowCraftAttackPreview(Gear gear, bool useHeader)
        {
            if (craftAttackPreviewButton == null)
                return;
            craftPreviewWeapon = gear?.Slot == GearSlot.Weapon ? gear : null;
            craftAttackPreviewButton.gameObject.SetActive(craftPreviewWeapon != null);
            if (craftPreviewWeapon == null)
                return;

            craftAttackPreviewButton.GetComponentInChildren<Text>(true).text =
                GameText.Get("warehouse.viewAttackRange", "View attack range");
            PositionCraftAttackPreview(useHeader);
        }

        private void PositionCraftAttackPreview(bool useHeader)
        {
            var button = (RectTransform)craftAttackPreviewButton.transform;
            RectTransform body = upgradeDetailsScroll.viewport;
            craftDetailsSize = body.rect.size;
            float belowText = upgradeDetailsScroll.content.rect.height + 8f;
            // 說明區高度和字級保持原樣。裝不下按鈕時改放空白的標題列右側。
            useHeader |= belowText + button.rect.height > body.rect.height;
            button.pivot = useHeader ? new Vector2(1f, 1f) : new Vector2(0f, 1f);
            button.anchorMin = button.anchorMax = new Vector2(useHeader ? 1f : body.anchorMin.x, 1f);
            button.anchoredPosition = useHeader ? new Vector2(-28f, -16f) :
                new Vector2(body.offsetMin.x, body.offsetMax.y - belowText);
        }

        private void ShowConfirmationMaterials()
        {
            if (confirmationMaterials == null || ordinaryRecipe == null)
                return;
            SetRecipeBounds((RectTransform)ordinaryRecipe.transform, .44f, 1f, 10f, -28f, 438f);
            ordinaryRecipe.gameObject.SetActive(true);
            ordinaryRecipe.PresentConfirmation(confirmationMaterials);
        }

        private void SetRecipeBounds(RectTransform card, float left, float right, float paddingLeft, float paddingRight, float top)
        {
            card.anchorMin = new Vector2(left, 0f);
            card.anchorMax = new Vector2(right, 0f);
            card.offsetMin = new Vector2(paddingLeft, primaryActions == null ? 119f : contentBottom);
            card.offsetMax = new Vector2(paddingRight, top);
        }

        private void ApplyPageDetailsLayout()
        {
            var rect = details.rectTransform;
            bool split = page == Page.Departure && districtPreview != null;
            rect.anchorMax = new Vector2(split ? .56f : 1f, 1f);
            if (page == Page.Shop && shopTotalPrice != null)
                rect.offsetMin = new Vector2(rect.offsetMin.x, 170f);
            if (page is Page.WorkshopSupplies or Page.WorkshopBlueprints)
            {
                rect.anchorMin = new Vector2(.44f, 0f);
                rect.offsetMin = new Vector2(64f, ExpandedRecipeTop + 10f);
                rect.offsetMax = new Vector2(-28f, -81f);
                return;
            }
            if (page == Page.Confirm && confirmationMaterials != null)
            {
                rect.anchorMin = new Vector2(.05f, .28f);
                rect.anchorMax = new Vector2(.40f, .77f);
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                return;
            }
            if (page == Page.Departure)
            {
                rect.anchorMin = new Vector2(.025f, .34f);
                rect.anchorMax = new Vector2(.41f, .78f);
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                return;
            }
            if (page == Page.Service || ShowsReturnGuest)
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
            CargoKind[] stock = ItemCatalog.Current.CargoKinds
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
                GameText.Get("warehouse.transferQuantity", "Transfer quantity · {0}", shopQuantity);
            if (!fits)
                summary += "\n" + GameText.Get("shop.redirect", "This order does not fit in the pack. Buy it into the warehouse.");
            Show(GameText.Get("shop.title", "Supply shop"), summary,
                new Command(GameText.Get("shop.buyPack", "Buy into backpack"), () => ConfirmPurchase(item, total, true), fits && total <= progress.credits),
                new Command(GameText.Get("shop.buyStock", "Buy into warehouse"), () => ConfirmPurchase(item, total, false), total <= progress.credits),
                new Command(GameText.Get("warehouse.less", "− Quantity"), () => { shopQuantity--; Render(); }, shopQuantity > 1),
                new Command(GameText.Get("warehouse.more", "+ Quantity"), () => { shopQuantity++; Render(); }, shopQuantity < CargoStack.MaximumStoredQuantity),
                new Command(GameText.Get("shop.buyBadge", "購買替身名牌"), ConfirmBadgePurchase,
                    progress.credits >= catalog.Balance(GearKind.SubstituteBadge).creditValue), Back());
            if (shopTotalPrice != null)
            {
                shopTotalPrice.text = GameText.Get("shop.zennTotal", "{0} Zenn", total);
                shopTotalPrice.gameObject.SetActive(true);
            }
        }

        private void ConfirmBadgePurchase()
        {
            int price = ItemCatalog.Current.Balance(GearKind.SubstituteBadge).creditValue;
            Confirm(GameText.Get("shop.confirmBadge", "花 {0} Zenn 購買替身名牌並存入倉庫？", price),
                () => Apply(CampaignRules.BuySubstituteBadge, GameText.Get("shop.bought", "Purchase saved."), Page.Shop));
        }

        private void RenderSupplyBlueprints()
        {
            ItemCatalog catalog = ItemCatalog.Current;
            CargoKind[] recipes = catalog.CraftableSupplies().ToArray();
            string title = GameText.Get("workshop.supplyTitle", "Craft supplies");
            if (recipes.Length == 0)
            {
                Show(title, GameText.Get("workshop.noSupplyRecipes", "No supply recipes available."), Back());
                return;
            }
            CargoKind selected = supplyRecipe.HasValue && recipes.Contains(supplyRecipe.Value) ? supplyRecipe.Value : recipes[0];
            var entries = recipes.Select(kind => RecipeListEntry(CargoStack.MaterialName(kind),
                $"×{catalog.CraftedQuantity(kind)}", catalog.Icon(kind),
                CampaignRules.CanCraft(progress, catalog.Recipe(kind), false))).ToArray();
            itemList.Show(title, entries, Array.IndexOf(recipes, selected), index =>
            {
                if (recipes[index] == selected)
                    return;
                supplyRecipe = recipes[index];
                float scroll = itemList.ScrollPosition;
                Render();
                itemList.ScrollPosition = scroll;
            }, true);
            ItemCatalog.CraftRecipe recipe = catalog.Recipe(selected);
            string product = $"{CargoStack.MaterialName(selected)} ×{catalog.CraftedQuantity(selected)}";
            string description = SupplyBlueprintDetails(catalog, selected);
            Show(title, product + "\n\n" + description, new Command(GameText.Get("workshop.craftSupply", "Craft into warehouse"),
                () => ConfirmRecipe(product, recipe, false,
                    () => Apply(p => CampaignRules.CraftSupply(p, selected), GameText.Get("workshop.supplyCrafted", "Supplies crafted."), Page.WorkshopSupplies),
                    description: description),
                CampaignRules.CanCraft(progress, recipe, false)), Back());
            PresentCraftCard(catalog.Icon(selected), recipe, boosted: false, gear: false);
            ShowScrollableDetails(details.text);
        }

        private static string SupplyBlueprintDetails(ItemCatalog catalog, CargoKind kind)
        {
            string description = ItemCatalog.Description(kind, showActual: true);
            int range = catalog.ThrowRange(kind);
            if (range == 0)
                return description;
            description += "\n" + GameText.Get("workshop.throwRange", "Throw range · {0} tiles", range);
            int radius = catalog.ImpactRadius(kind);
            if (radius > 0)
                description += "\n" + GameText.Get("workshop.impactRadius", "Impact radius · {0} tiles", radius);
            return description;
        }

        private static ItemListView.Entry RecipeListEntry(string name, string note, Sprite icon, bool available) =>
            new(name, available ? note : GameText.Get("workshop.needMaterials", "Materials needed"), icon,
                noteColor: available ? null : WorkshopRecipeCard.MaterialShortageColor);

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
