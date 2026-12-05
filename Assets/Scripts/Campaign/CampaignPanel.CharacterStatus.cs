using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        private const float ExpandedRecipeTop = 280f;

        [SerializeField] private Button characterStatusButton;
        [SerializeField] private Text warehouseLoadout;
        [SerializeField] private Image ledgerZenn;
        [SerializeField] private Text shopTotalPrice;
        [SerializeField] private Image supplyCraftIcon;
        [SerializeField] private ScrollRect upgradeDetailsScroll;
        [SerializeField] private Text upgradeDetailsText;

        private Page characterStatusFrom;

        private void BindCharacterStatus()
        {
            if (characterStatusButton != null)
                characterStatusButton.onClick.AddListener(() =>
                {
                    if (page == Page.CharacterStatus)
                    {
                        Navigate(characterStatusFrom);
                        return;
                    }
                    characterStatusFrom = page;
                    Navigate(Page.CharacterStatus);
                });
        }

        // 摘要與詳情讀取已穿戴的配裝。倉庫只瀏覽物品時不改變這組數值。
        private string LoadoutNumbers(ExpeditionLoadout loadout) => GameText.Get("depot.loadoutNumbers",
            "Starting HP {0}/{1}   ·   ATK {2}   ·   DEF {3}", loadout.MaxHealth, loadout.MaxHealth,
            loadout.Attack, loadout.Defense);

        private void UpdateCharacterStatusSurfaces()
        {
            if (ledgerZenn != null)
                ledgerZenn.gameObject.SetActive(progress != null);
            if (characterStatusButton != null)
            {
                characterStatusButton.gameObject.SetActive(progress != null);
                characterStatusButton.interactable = page is not (Page.Confirm or Page.AbandonConfirm) && craftedGear == null;
                characterStatusButton.GetComponentInChildren<Text>(true).text =
                    GameText.Get("depot.characterStatus", "Character status");
            }
            if (warehouseLoadout != null)
            {
                bool visible = progress != null && page == Page.Warehouse;
                warehouseLoadout.gameObject.SetActive(visible);
                if (visible)
                    warehouseLoadout.text = LoadoutNumbers(progress.PrepareLoadout());
            }
            if (supplyCraftIcon != null)
                supplyCraftIcon.gameObject.SetActive(false);
            if (shopTotalPrice != null)
                shopTotalPrice.gameObject.SetActive(false);
            if (upgradeDetailsScroll != null)
                upgradeDetailsScroll.gameObject.SetActive(false);
            details.gameObject.SetActive(true);
        }

        private void RenderCharacterStatus()
        {
            ExpeditionLoadout loadout = progress.PrepareLoadout();
            var equipment = new ItemListView.Entry[3];
            for (int index = 0; index < equipment.Length; index++)
            {
                GearSlot slot = (GearSlot)index;
                Gear item = loadout.Equipped(slot);
                equipment[index] = new ItemListView.Entry(GameText.Ui(slot.ToString()),
                    item == null ? GameText.Ui(slot == GearSlot.Weapon ? "Unarmed" : "Empty") :
                        $"{item.Name} +{item.level}",
                    item == null ? null : ItemCatalog.Current.Icon(item.kind));
            }
            itemList.Show(GameText.Get("cargo.sectionEquipped", "Equipped"), equipment, -1, null, false);
            Show(GameText.Get("depot.characterStatus", "Character status"), LoadoutNumbers(loadout),
                new Command(GameText.Get("service.back", "Back to service"), () => Navigate(characterStatusFrom)));
        }

        private void ShowUpgradeDescription(string description)
        {
            if (upgradeDetailsScroll == null)
                return;
            details.gameObject.SetActive(false);
            RectTransform viewport = upgradeDetailsScroll.viewport;
            viewport.offsetMin = new Vector2(viewport.offsetMin.x, ExpandedRecipeTop + 11f);
            upgradeDetailsText.text = description;
            upgradeDetailsScroll.gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(upgradeDetailsScroll.content);
            upgradeDetailsScroll.StopMovement();
            upgradeDetailsScroll.verticalNormalizedPosition = 1f;
        }
    }
}
