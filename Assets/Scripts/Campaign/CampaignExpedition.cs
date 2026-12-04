using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dandelion.Campaign
{
    [DefaultExecutionOrder(-100)]
    public sealed class CampaignExpedition : MonoBehaviour
    {
        [SerializeField] private ExpeditionController expedition;

        private void Awake()
        {
            CampaignFlow.DispatchVisit visit = CampaignFlow.TakeDispatch();
            if (visit == null)
                return;
            var save = new CampaignDispatchSave(CampaignFlow.Store, visit.ProfileId, visit.Id, visit.Revision);
            expedition.PrepareDispatch(save, visit.Id, visit.Loadout, visit.Layout, visit.Difficulty, visit.Seed,
                () => SceneManager.LoadScene(CampaignFlow.DepotScene), visit.District, visit.GeneratedLayout);
        }
    }
}
