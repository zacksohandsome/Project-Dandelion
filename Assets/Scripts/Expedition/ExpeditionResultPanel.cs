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
        [SerializeField] private GameObject defeatBackdrop;
        [SerializeField] private Text defeatMessage;
        [SerializeField] private Text defeatSummary;
        private Color evacuationHeadingColor;
        private int defeatLine;

        public Button Leave => leave;
        public bool ShowingDefeat => defeatLine != 0 && gameObject.activeInHierarchy;

        private void Awake() => evacuationHeadingColor = heading.color;

        public void Present(ExpeditionState state, ExpeditionSettlement settlement, bool campaign)
        {
            gameObject.SetActive(true);
            if (state.result == ExpeditionResult.Defeated)
            {
                PresentDefeat(state, settlement, campaign);
                return;
            }
            SetDefeatLayout(false);
            heading.color = evacuationHeadingColor;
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
            AddCargoRows(settlement?.equipped, GameText.Ui("Equipped"));
            AddCargoRows(settlement?.deposited, GameText.Get("settlement.toWarehouse", "Warehouse"));
            AddCargoRows(settlement?.carried, GameText.Get("settlement.toNextPack", "Next expedition"));

            void AddCargoRows(List<CargoStack> stacks, string destination)
            {
                if (stacks == null)
                    return;
                foreach (CargoStack stack in stacks)
                {
                    Sprite icon = catalog == null ? null : stack.gear != null ? catalog.Icon(stack.gear.kind) : catalog.Icon(stack.kind);
                    rows.Add(new ItemListView.Entry(stack.Label, destination, icon));
                }
            }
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

        // 每次陣亡只抽一次文案，語言切換或畫面重繪時保留同一句。
        private void PresentDefeat(ExpeditionState state, ExpeditionSettlement settlement, bool campaign)
        {
            bool opening = defeatLine == 0;
            if (opening)
                defeatLine = Random.Range(1, 6);
            SetDefeatLayout(true);
            heading.color = new Color(1f, .51f, .51f);
            heading.text = GameText.Get("settlement.defeatTitle", "Dispatch failed");
            defeatMessage.text = GameText.Get($"settlement.defeatLine{defeatLine}", "The maze rejected the delivery. Receiving still accepts returns.");
            defeatSummary.text = settlement?.Summary ?? GameText.Get("settlement.defeatTrial", "+{0} XP earned", state.experience);
            leaveLabel.text = campaign ? GameText.Get("settlement.returnDepot", "Return to depot") : GameText.Ui("Return to trial menu");
            if (opening)
            {
                defeatBackdrop.transform.SetAsLastSibling();
                transform.SetAsLastSibling();
                leave.Select();
            }
        }

        private void SetDefeatLayout(bool defeated)
        {
            defeatBackdrop.SetActive(defeated);
            defeatMessage.gameObject.SetActive(defeated);
            defeatSummary.gameObject.SetActive(defeated);
            totals.gameObject.SetActive(!defeated);
            if (creditsTotal != null)
                creditsTotal.gameObject.SetActive(!defeated);
            if (defeated)
                loot.Hide();
        }

        public void Hide()
        {
            defeatLine = 0;
            defeatBackdrop.SetActive(false);
            gameObject.SetActive(false);
        }
    }
}
