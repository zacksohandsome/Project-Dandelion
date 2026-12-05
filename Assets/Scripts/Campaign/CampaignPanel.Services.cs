using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private GameObject serviceBar;
        [SerializeField] private Button[] serviceButtons;
        [SerializeField] private Text[] serviceLabels;
        [SerializeField] private Text[] serviceCaptions;
        [SerializeField] private GameObject[] serviceIndicators;

        private static readonly (Page MainPage, string Label, string CaptionKey, string Caption)[] Services =
        {
            (Page.Departure, "Dispatcher", "depot.service.dispatch", "Choose an assignment"),
            (Page.Warehouse, "Warehouse", "depot.service.warehouse", "Manage stored gear"),
            (Page.Workshop, "Workshop", "depot.service.workshop", "Craft and upgrade"),
            (Page.Insurance, "Insurance", "depot.service.insurance", "Protect your gear"),
            (Page.Training, "Training & storage", "depot.service.training", "Train and expand"),
            (Page.Shop, "Supply shop", "depot.service.shop", "Buy field supplies"),
        };

        private bool HasServiceBar => serviceBar != null;

        private void ConfigureServiceLayout()
        {
            if (primaryActions == null || secondaryActions == null)
                return;
            primaryActionHome = primaryActions.anchoredPosition;
            listBaseBottom = ((RectTransform)itemList.transform).offsetMin;
            packBaseBottom = ((RectTransform)draftPackList.transform).offsetMin;
        }

        // 單排按鈕與底端對齊，把空出的第二排高度還給正文。
        private void ArrangeServiceActions(int actionCount)
        {
            if (primaryActions == null || secondaryActions == null)
                return;
            bool twoRows = actionCount > 4;
            primaryActions.anchoredPosition = new Vector2(primaryActionHome.x,
                twoRows ? primaryActionHome.y : secondaryActions.anchoredPosition.y);
            contentBottom = ((RectTransform)primaryActions.parent).offsetMin.y + primaryActions.offsetMax.y + 12f;
            ((RectTransform)itemList.transform).offsetMin = new Vector2(listBaseBottom.x, contentBottom);
            ((RectTransform)draftPackList.transform).offsetMin = new Vector2(packBaseBottom.x, contentBottom);
        }

        private void BindServiceBar()
        {
            if (!HasServiceBar)
                return;
            for (int index = 0; index < Services.Length; index++)
            {
                Page target = Services[index].MainPage;
                serviceButtons[index].onClick.AddListener(() => OpenService(target));
            }
        }

        private void RenderServiceBar()
        {
            if (!HasServiceBar)
                return;
            serviceBar.SetActive(progress != null);
            if (progress == null)
                return;
            Page current = page == Page.Confirm ? confirmFrom : page;
            if (current == Page.CharacterStatus)
                current = characterStatusFrom;
            current = current switch
            {
                Page.WorkshopBlueprints or Page.WorkshopSupplies or Page.WorkshopUpgrade => Page.Workshop,
                Page.Pockets or Page.Expansion => Page.Training,
                Page.Service => servicePage,
                Page.Warehouse when servicePage == Page.Departure => Page.Departure,
                Page.AttackPreview => Page.Departure,
                Page.Depot when progress.HasDispatch => Page.Departure,
                Page.AbandonConfirm => Page.Departure,
                _ => current
            };
            for (int index = 0; index < Services.Length; index++)
            {
                var service = Services[index];
                bool selectedService = current == service.MainPage;
                serviceButtons[index].interactable = page is not (Page.Confirm or Page.AbandonConfirm) && (!progress.HasDispatch || index == 0);
                serviceLabels[index].text = service.MainPage switch
                {
                    Page.Shop => GameText.Get("shop.title", service.Label),
                    Page.Training => GameText.Get("training.expandTitle", "Training & slot expansion"),
                    _ => GameText.Ui(service.Label),
                };
                serviceCaptions[index].text = GameText.Get(service.CaptionKey, service.Caption);
                serviceIndicators[index].SetActive(selectedService);
            }
        }
    }
}
