using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private Button settingsButton;
        [SerializeField] private GameSettingsPanel settingsPanel;

        private bool SettingsOpen => settingsPanel != null && settingsPanel.gameObject.activeInHierarchy;

        private void BindSettings()
        {
            if (settingsButton != null && settingsPanel != null)
                settingsButton.onClick.AddListener(() => settingsPanel.Open(settingsButton.Select));
        }

        private void RefreshSettingsEntry()
        {
            if (settingsButton == null)
                return;
            settingsButton.interactable = page is not (Page.Confirm or Page.AbandonConfirm) && craftedGear == null;
            settingsButton.GetComponentInChildren<Text>().text = GameText.Get("settings.title", "Settings");
        }
    }
}
