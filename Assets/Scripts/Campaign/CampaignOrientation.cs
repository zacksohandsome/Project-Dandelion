using Dandelion.Expedition;
using UnityEngine;

namespace Dandelion.Campaign
{
    [DefaultExecutionOrder(-100)]
    public sealed class CampaignOrientation : MonoBehaviour
    {
        [SerializeField] private ExpeditionController expedition;
        [SerializeField] private CampaignFieldMenu fieldMenu;

        // 從標題或據點進入測驗時，先綁定 ExpeditionController 的通關回呼及共用場地選單。
        private void Awake()
        {
            CampaignFlow.OrientationVisit visit = CampaignFlow.TakeOrientation();
            if (visit != null)
                expedition.PrepareOrientation(() => Complete(visit), ReturnToDepot);
            expedition.EnableCampaignMenu();
            fieldMenu.Configure(visit?.ProfileId, expedition.SetCampaignMenuOpen, expedition);
        }

        private static bool Complete(CampaignFlow.OrientationVisit visit)
        {
            // 首次通過須先寫入進度才開放出勤。寫入失敗時保留結果，由玩家再次確認。
            if (!visit.Review && CampaignFlow.Store.Update(visit.ProfileId, MarkPassed) != CampaignChange.Applied)
                return false;

            ReturnToDepot();
            return true;
        }

        private static void ReturnToDepot() => CampaignFlow.ReturnFromDispatch(null);

        private static bool MarkPassed(CampaignProgress progress)
        {
            progress.orientationPassed = true;
            return true;
        }
    }
}
