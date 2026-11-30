using Dandelion.Expedition;
using UnityEngine;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private ServiceRoster serviceRoster;
        private ServicePortraitPanel serviceView;
        private ServiceRole? activeService;
        private bool showIntroduction;

        private void RenderServiceDialogue()
        {
            if (title || serviceRoster == null)
                return;

            ServiceRole? role = page switch
            {
                Page.Departure => ServiceRole.Dispatch,
                Page.Warehouse => ServiceRole.Warehouse,
                Page.Insurance => ServiceRole.Insurance,
                Page.Workshop => ServiceRole.Workshop,
                Page.Training or Page.Pockets => ServiceRole.Training,
                _ => null
            };
            if (!role.HasValue || progress == null)
            {
                if (serviceView != null)
                    serviceView.Present(null, false);
                if (page != Page.Confirm)
                    activeService = null;
                return;
            }

            ServiceDialogue dialogue = serviceRoster.Find(role.Value);
            if (dialogue == null)
                return;
            if (activeService != role)
            {
                activeService = role;
                int mask = 1 << (int)role.Value;
                showIntroduction = (progress.briefedServices & mask) == 0;
                if (showIntroduction && CampaignFlow.Store.Update(progress.profileId, current =>
                {
                    current.briefedServices |= mask;
                    return true;
                }) == CampaignChange.Applied)
                    Reload();
            }
            if (serviceView == null)
                serviceView = ServicePortraitPanel.Create(details.transform.parent, details.font, new Vector2(.045f, .042f), new Vector2(.955f, .30f));
            serviceView.Present(dialogue, showIntroduction);
        }
    }
}
