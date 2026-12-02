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
            specimensRow.gameObject.SetActive(boosted);
            ShowMaterial(partsIcon, parts, catalog, CargoKind.Parts, progress.parts, recipe.parts);
            if (boosted)
                ShowMaterial(specimensIcon, specimens, catalog, CargoKind.Specimen, progress.specimens, recipe.boostSpecimens);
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
            string name = CargoStack.MaterialName(kind);
            bool insufficient = owned < required;
            label.text = GameText.Get("workshop.materialAmount", "{0}  {1}/{2}", name, owned, required);
            label.color = insufficient ? shortageColor : sufficientColor;
        }
    }
}
