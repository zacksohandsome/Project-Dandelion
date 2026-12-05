using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private Button settingsButton;
        [SerializeField] private GameSettingsPanel settingsPanel;
        private Page menuFrom;
        private bool confirmingQuit;

        private bool SettingsOpen => settingsPanel != null && settingsPanel.gameObject.activeInHierarchy;

        private void BindSettings()
        {
            if (settingsButton != null)
                settingsButton.onClick.AddListener(ToggleDepotMenu);
        }

        private void OpenSettings()
        {
            if (settingsPanel != null)
                settingsPanel.Open(SelectFirstAvailable);
        }

        private void RefreshSettingsEntry()
        {
            if (settingsButton == null)
                return;
            settingsButton.gameObject.SetActive(!title);
            settingsButton.interactable = page is not (Page.Confirm or Page.AbandonConfirm) && craftedGear == null;
            settingsButton.GetComponentInChildren<Text>().text = GameText.Get("menu.title", "Menu");
        }

        private void ToggleDepotMenu()
        {
            if (SettingsOpen)
                return;
            if (page == Page.Menu)
            {
                Navigate(menuFrom);
                return;
            }
            menuFrom = page;
            Navigate(Page.Menu);
        }

        private void RenderDepotMenu() =>
            Show(GameText.Get("menu.title", "Menu"), "",
                new Command(GameText.Get("collection.title", "Collection"), OpenCollection, collectionDetails != null),
                new Command(GameText.Get("settings.title", "Settings"), OpenSettings, settingsPanel != null),
                new Command(GameText.Get("menu.quit", "Quit game"), ConfirmQuit),
                new Command(GameText.Get("menu.continue", "Continue game"), () => Navigate(menuFrom)));

        private void ConfirmQuit() => Confirm(GameText.Get("menu.quitPrompt", "Quit the game? Your saved progress will be available when you return."),
            Application.Quit, quit: true);
    }
}
