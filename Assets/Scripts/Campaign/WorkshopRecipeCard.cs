using System.Collections.Generic;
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

        public void PresentSupply(CampaignProgress progress, ItemCatalog.CraftRecipe recipe)
        {
            heading.text = GameText.Get("workshop.supplyMaterials", "Required materials");
            odds.text = "";
            ShowMaterials(progress, recipe.Requirements(false), showSource: true);
        }

        public void PresentUpgrade(CampaignProgress progress, Gear item, Sprite zenn)
        {
            heading.text = GameText.Get("workshop.upgradeMaterials", "Upgrade materials");
            odds.text = "";
            var parts = new ItemCatalog.MaterialAmount { kind = CargoKind.Parts, quantity = item.UpgradeParts };
            var rows = new List<ItemListView.Entry>
            {
                RequirementRow(CargoStack.MaterialName(parts.kind), ItemCatalog.Current.Icon(parts.kind),
                    progress.MaterialQuantity(parts.kind), parts.quantity)
            };
            if (item.UpgradePremium > 0)
                rows.Add(RequirementRow(GameText.Get("workshop.premium", "{0} Zenn premium top-up", item.UpgradePremium),
                    zenn, progress.credits, item.UpgradePremium));
            ShowRows(rows);
        }

        private void ShowMaterials(CampaignProgress progress, IEnumerable<ItemCatalog.MaterialAmount> requirements, bool showSource = false)
        {
            var rows = new List<ItemListView.Entry>();
            var requested = requirements.ToArray();
            foreach (ItemCatalog.MaterialAmount material in requested)
                rows.Add(RequirementRow(CargoStack.MaterialName(material.kind), ItemCatalog.Current.Icon(material.kind),
                    progress.MaterialQuantity(material.kind), material.quantity));
            if (rows.Count == 0)
                rows.Add(new ItemListView.Entry(GameText.Get("workshop.noMaterials", "No materials needed"), "", null, isSection: true));
            ShowRows(rows, showSource ? requested : null);
        }

        private void ShowRows(List<ItemListView.Entry> rows, ItemCatalog.MaterialAmount[] sources = null)
        {
            materials.Show("", rows, -1, index =>
            {
                materials.Select(index);
                if (sources == null || index >= sources.Length)
                    return;
                string source = ItemCatalog.Current.MaterialSource(sources[index].kind);
                odds.text = string.IsNullOrEmpty(source) ? "" : GameText.Get("workshop.source", "Source: {0}", source);
            }, true);
            materials.ScrollPosition = 1f;
        }

        private ItemListView.Entry RequirementRow(string name, Sprite icon, int owned, int required)
        {
            bool missing = owned < required;
            string amount = missing ? GameText.Get("workshop.missingQuantity", "{0}/{1} · Missing", owned, required) :
                $"{owned}/{required}";
            return new ItemListView.Entry(name, amount, icon, rightNote: true,
                textColor: missing ? shortageColor : sufficientColor, wrapLabel: true);
        }
    }
}
