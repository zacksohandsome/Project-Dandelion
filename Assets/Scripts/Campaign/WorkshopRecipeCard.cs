using System;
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
        [SerializeField] private Text materialSource;
        [SerializeField] private Button modeButton;
        [SerializeField] private Text modeButtonLabel;
        private Action switchMode;

        private void Awake()
        {
            if (modeButton != null)
                modeButton.onClick.AddListener(() => switchMode?.Invoke());
        }
        [SerializeField] private ItemListView materials;
        [SerializeField] private Color sufficientColor = new(.88f, .94f, .94f);
        internal static readonly Color MaterialShortageColor = new(1f, .44f, .45f);

        public void Present(CampaignProgress progress, ItemCatalog.CraftRecipe recipe, bool boosted, Action changeMode)
        {
            heading.text = GameText.Get(boosted ? "workshop.boostedRecipe" : "workshop.ordinaryRecipe",
                boosted ? "Boosted recipe" : "Ordinary recipe");
            odds.text = CampaignRules.Odds(boosted);
            ConfigureMode(recipe.SupportsBoosted ? changeMode : null, boosted);
            ShowMaterials(progress, recipe.Requirements(boosted), showSource: true);
        }

        public void PresentSupply(CampaignProgress progress, ItemCatalog.CraftRecipe recipe)
        {
            heading.text = GameText.Get("workshop.supplyMaterials", "Required materials");
            odds.text = "";
            ConfigureMode(null);
            ShowMaterials(progress, recipe.Requirements(false), showSource: true);
        }

        public void PresentConfirmation(IEnumerable<ItemCatalog.MaterialAmount> requirements)
        {
            heading.text = GameText.Get("workshop.supplyMaterials", "Required materials");
            odds.text = "";
            ConfigureMode(null);
            var rows = requirements.Select(material => new ItemListView.Entry(CargoStack.MaterialName(material.kind),
                $"×{material.quantity}", ItemCatalog.Current.Icon(material.kind), rightNote: true, wrapLabel: true)).ToList();
            if (rows.Count == 0)
                rows.Add(new ItemListView.Entry(GameText.Get("workshop.noMaterials", "No materials needed"), "", null, isSection: true));
            materials.Show("", rows, -1, null, false);
            materials.ScrollPosition = 1f;
        }

        public void PresentUpgrade(CampaignProgress progress, Gear item, Sprite zenn)
        {
            heading.text = GameText.Get("workshop.upgradeMaterials", "Upgrade materials");
            odds.text = "";
            ConfigureMode(null);
            var parts = new ItemCatalog.MaterialAmount { kind = CargoKind.Parts, quantity = item.UpgradeParts };
            var rows = new List<ItemListView.Entry>
            {
                RequirementRow(CargoStack.MaterialName(parts.kind), ItemCatalog.Current.Icon(parts.kind),
                    progress.MaterialQuantity(parts.kind), parts.quantity, labelShortage: true)
            };
            if (item.UpgradePremium > 0)
                rows.Add(RequirementRow(GameText.Get("workshop.premium", "{0} Zenn premium top-up", item.UpgradePremium),
                    zenn, progress.credits, item.UpgradePremium, labelShortage: true));
            ShowRows(rows);
        }

        private void ConfigureMode(Action changeMode, bool boosted = false)
        {
            switchMode = changeMode;
            if (modeButton != null)
            {
                modeButton.gameObject.SetActive(changeMode != null);
                modeButtonLabel.text = boosted
                    ? GameText.Get("workshop.switchOrdinary", "Show ordinary")
                    : GameText.Get("workshop.switchBoosted", "Show boosted");
            }
            if (materialSource != null)
                materialSource.text = "";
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
                if (materialSource != null)
                    materialSource.text = string.IsNullOrEmpty(source) ? "" : GameText.Get("workshop.source", "Source: {0}", source);
                else
                    odds.text = string.IsNullOrEmpty(source) ? "" : GameText.Get("workshop.source", "Source: {0}", source);
            }, true);
            materials.ScrollPosition = 1f;
        }

        private ItemListView.Entry RequirementRow(string name, Sprite icon, int owned, int required, bool labelShortage = false)
        {
            bool missing = owned < required;
            string amount = missing && labelShortage ? GameText.Get("workshop.missingQuantity", "{0}/{1} · Missing", owned, required) :
                $"{owned}/{required}";
            return new ItemListView.Entry(name, amount, icon, rightNote: true,
                textColor: missing ? MaterialShortageColor : sufficientColor, wrapLabel: true);
        }
    }
}
