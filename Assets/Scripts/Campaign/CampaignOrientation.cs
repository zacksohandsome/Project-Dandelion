using Dandelion.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed class CampaignOrientation : MonoBehaviour
    {
        [SerializeField] private PrototypeRoom exam;
        [SerializeField] private Button continueButton;
        [SerializeField] private Text outcome;
        [SerializeField] private CampaignFieldMenu fieldMenu;

        private CampaignFlow.OrientationVisit visit;

        private void Awake()
        {
            visit = CampaignFlow.TakeOrientation();
            if (visit == null)
                return;
            continueButton.onClick.AddListener(ReturnToDepot);
            exam.Finished += ShowResult;
            if (fieldMenu != null)
                fieldMenu.Configure(visit.ProfileId, exam.SetMenuOpen);
            RefreshText();
        }

        private void OnEnable() => GameText.Changed += RefreshText;
        private void OnDisable() => GameText.Changed -= RefreshText;

        private void RefreshText() => continueButton.GetComponentInChildren<Text>(true).text = GameText.Ui("Continue to depot");

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (visit == null || keyboard == null || !Application.isFocused || (fieldMenu != null && fieldMenu.IsOpen))
                return;
            if (keyboard.enterKey.wasPressedThisFrame && continueButton.gameObject.activeInHierarchy)
                ReturnToDepot();
            else if (fieldMenu == null && keyboard.qKey.wasPressedThisFrame)
                SceneManager.LoadScene(CampaignFlow.DepotScene);
        }

        private void ShowResult(RoomResult result) => continueButton.gameObject.SetActive(result == RoomResult.Escaped);

        private void ReturnToDepot()
        {
            if (!visit.Review && CampaignFlow.Store.Update(visit.ProfileId, CompleteOrientation) != CampaignChange.Applied)
            {
                outcome.text = GameText.Ui("Save failed · select Continue again");
                return;
            }
            SceneManager.LoadScene(CampaignFlow.DepotScene);
        }

        private static bool CompleteOrientation(CampaignProgress progress)
        {
            progress.orientationPassed = true;
            return true;
        }
    }
}
