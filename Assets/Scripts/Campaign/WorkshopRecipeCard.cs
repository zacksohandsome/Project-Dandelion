using System.Collections.Generic;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed class WorkshopRecipeCard : MonoBehaviour
    {
        [SerializeField] private Text heading;
        [SerializeField] private Text odds;
        [SerializeField] private ItemListView materials;
        [SerializeField] private Color sufficientColor = new(.88f, .94f, .94f);
        [SerializeField] private Color shortageColor = new(1f, .58f, .47f);

        public void Present(CampaignProgress progress, ItemCatalog.CraftRecipe recipe, bool boosted)
        {
            heading.text = GameText.Get(boosted ? "workshop.boostedRecipe" : "workshop.ordinaryRecipe",
                boosted ? "Boosted recipe" : "Ordinary recipe");
            odds.text = CampaignRules.Odds(boosted);
            ShowMaterials(progress, recipe.Requirements(boosted));
        }

        public void PresentUpgrade(CampaignProgress progress, Gear item)
        {
            heading.text = GameText.Get("workshop.upgradeMaterials", "Upgrade materials");
            odds.text = item.insured ? GameText.Get("workshop.premium", "{0} Zenn premium top-up", item.UpgradePremium) : "";
            ShowMaterials(progress, new[] { new ItemCatalog.MaterialAmount { kind = CargoKind.Parts, quantity = item.UpgradeParts } });
        }

        private void ShowMaterials(CampaignProgress progress, IEnumerable<ItemCatalog.MaterialAmount> requirements)
        {
            var rows = new List<ItemListView.Entry>();
            foreach (ItemCatalog.MaterialAmount material in requirements)
            {
                int owned = progress.MaterialQuantity(material.kind);
                bool missing = owned < material.quantity;
                string amount = missing ? GameText.Get("workshop.missingQuantity", "{0}/{1} · Missing", owned, material.quantity) :
                    $"{owned}/{material.quantity}";
                rows.Add(new ItemListView.Entry(CargoStack.MaterialName(material.kind), amount, ItemCatalog.Current.Icon(material.kind),
                    rightNote: true, textColor: missing ? shortageColor : sufficientColor, wrapLabel: true));
            }
            if (rows.Count == 0)
                rows.Add(new ItemListView.Entry(GameText.Get("workshop.noMaterials", "No materials needed"), "", null, isSection: true));
            materials.Show("", rows, -1, materials.Select, true);
            materials.ScrollPosition = 1f;
        }
    }
}
