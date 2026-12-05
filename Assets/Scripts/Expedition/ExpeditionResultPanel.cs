using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed class ExpeditionResultPanel : MonoBehaviour
    {
        [SerializeField] private Text heading;
        [SerializeField] private Text totals;
        [SerializeField] private Text creditsTotal;
        [SerializeField] private ItemListView loot;
        [SerializeField] private Button leave;
        [SerializeField] private Text leaveLabel;

        public Button Leave => leave;

        public void Present(ExpeditionState state, ExpeditionSettlement settlement, bool campaign)
        {
            gameObject.SetActive(true);
            heading.text = GameText.Ui("Successful evacuation");
            int experience = settlement?.experience ?? state.experience;
            int credits = settlement?.credits ?? state.vouchers / 2;
            totals.text = creditsTotal == null ? GameText.Get("settlement.totals", "+{0} XP   •   +{1} Zenn", experience, credits)
                : GameText.Get("settlement.xp", "+{0} XP", experience);
            if (creditsTotal != null)
                creditsTotal.text = "+" + GameText.Get("shop.zennTotal", "{0} Zenn", credits);
            leaveLabel.text = GameText.Ui(campaign ? "Back to depot" : "Return to trial menu");

            var rows = new List<ItemListView.Entry>();
            ItemCatalog catalog = ItemCatalog.Current;
            if (settlement != null)
                foreach (CargoStack stack in settlement.deposited)
                {
                    Sprite icon = catalog == null ? null : stack.gear != null ? catalog.Icon(stack.gear.kind) : catalog.Icon(stack.kind);
                    rows.Add(new ItemListView.Entry(stack.Label, GameText.Get("settlement.toWarehouse", "Warehouse"), icon));
                }
            string carried = GameText.Get("settlement.toNextPack", "Next expedition");
            if (settlement?.carried != null)
                foreach (CargoStack item in settlement.carried)
                    rows.Add(new ItemListView.Entry(item.Label, carried, catalog == null ? null : catalog.Icon(item.kind)));
            if (settlement?.hasRecoveredSample ?? state.hasTrialDrink)
            {
                ResearchFormula sample = settlement?.recoveredSample ?? state.researchFormula;
                rows.Add(new ItemListView.Entry(ResearchSamples.Name(sample),
                    GameText.Get("settlement.sampleRecovered", "Reclaimed by research"), catalog == null ? null : catalog.Icon(sample)));
            }
            string title = rows.Count > 0 ? GameText.Get("settlement.cargoDestination", "Recovered items") :
                GameText.Ui(campaign ? "No new cargo deposited." : "Trial complete.");
            loot.Show(title, rows, -1, null, false);
        }

        public void Hide() => gameObject.SetActive(false);
    }
}
