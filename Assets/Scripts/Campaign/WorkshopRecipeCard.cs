using System.Linq;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed class WorkshopRecipeCard : MonoBehaviour
    {
        [SerializeField] private Text heading;
        [SerializeField] private Text odds;
        [SerializeField] private RectTransform specimensRow;
        [SerializeField] private Image partsIcon;
        [SerializeField] private Image specimensIcon;
        [SerializeField] private Text parts;
        [SerializeField] private Text specimens;
        [SerializeField] private Color sufficientColor = new(.88f, .94f, .94f);
        [SerializeField] private Color shortageColor = new(1f, .58f, .47f);

        public void Present(CampaignProgress progress, ItemCatalog.CraftRecipe recipe, bool boosted)
        {
            ItemCatalog catalog = ItemCatalog.Current;
            heading.text = GameText.Get(boosted ? "workshop.boostedRecipe" : "workshop.ordinaryRecipe",
                boosted ? "Boosted recipe" : "Ordinary recipe");
            odds.text = CampaignRules.Odds(boosted);
            ItemCatalog.MaterialAmount[] requirements = recipe.Requirements(boosted).ToArray();
            specimensRow.gameObject.SetActive(requirements.Length > 1);
            if (requirements.Length == 0)
            {
                ItemCatalog.ShowIcon(partsIcon, null);
                parts.text = GameText.Get("workshop.noMaterials", "No materials needed");
                parts.color = sufficientColor;
                return;
            }
            ItemCatalog.MaterialAmount first = requirements[0];
            ShowMaterial(partsIcon, parts, catalog, first.kind, progress.MaterialQuantity(first.kind), first.quantity);
            if (requirements.Length <= 1)
                return;
            if (requirements.Length == 2)
            {
                ItemCatalog.MaterialAmount second = requirements[1];
                ShowMaterial(specimensIcon, specimens, catalog, second.kind, progress.MaterialQuantity(second.kind), second.quantity);
                return;
            }
            ItemCatalog.ShowIcon(specimensIcon, null);
            specimens.color = sufficientColor;
            specimens.text = string.Join("  ·  ", requirements.Skip(1).Select(requirement =>
            {
                int available = progress.MaterialQuantity(requirement.kind);
                Color color = available < requirement.quantity ? shortageColor : sufficientColor;
                return $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{MaterialAmount(requirement.kind, available, requirement.quantity)}</color>";
            }));
        }

        public void PresentUpgrade(CampaignProgress progress, Gear item)
        {
            heading.text = GameText.Get("workshop.upgradeMaterials", "Upgrade materials");
            odds.text = item.insured ? GameText.Get("workshop.premium", "{0} Zenn premium top-up", item.UpgradePremium) : "";
            specimensRow.gameObject.SetActive(false);
            ShowMaterial(partsIcon, parts, ItemCatalog.Current, CargoKind.Parts, progress.parts, item.UpgradeParts);
        }

        private void ShowMaterial(Image icon, Text label, ItemCatalog catalog, CargoKind kind, int owned, int required)
        {
            ItemCatalog.ShowIcon(icon, catalog.Icon(kind));
            bool insufficient = owned < required;
            label.text = MaterialAmount(kind, owned, required);
            label.color = insufficient ? shortageColor : sufficientColor;
        }

        private static string MaterialAmount(CargoKind kind, int owned, int required) =>
            GameText.Get("workshop.materialAmount", "{0}  {1}/{2}", CargoStack.MaterialName(kind), owned, required);
    }
}
