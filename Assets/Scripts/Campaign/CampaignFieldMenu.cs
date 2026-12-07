using System;
using System.Linq;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    [DefaultExecutionOrder(-200)]
    public sealed class CampaignFieldMenu : MonoBehaviour
    {
        private enum View { Closed, Menu, Settings, Return, Quit }

        [SerializeField] private Button open;
        [SerializeField] private GameObject shade;
        [SerializeField] private GameObject panel;
        [SerializeField] private Text heading;
        [SerializeField] private ScrollRect bodyScroll;
        [SerializeField] private Text body;
        [SerializeField] private Button resume;
        [SerializeField] private Button settings;
        [SerializeField] private Button returnToDepot;
        [SerializeField] private Button quit;
        [SerializeField] private Button cancel;
        [SerializeField] private Button confirm;
        [SerializeField] private Button retry;
        [SerializeField] private GameSettingsPanel settingsPanel;
        [SerializeField] private CanvasGroup[] blockedCanvases = Array.Empty<CanvasGroup>();

        private string profileId;
        private ExpeditionController expedition;
        private Action<bool> blockInput;
        private View view;
        private string error;
        private bool quitQueued;
        private (bool Busy, bool Failed) presentedStatus;
        private int closedFrame = -1;
        private bool[] originalInteractability;

        public bool IsOpen => view != View.Closed || closedFrame == Time.frameCount;

        public void Configure(string profile, Action<bool> block, ExpeditionController field = null)
        {
            profileId = profile;
            blockInput = block;
            expedition = field;
            originalInteractability = new bool[blockedCanvases.Length];
            Render();
        }

        private void Awake()
        {
            open.onClick.AddListener(Open);
            resume.onClick.AddListener(Close);
            settings.onClick.AddListener(OpenSettings);
            returnToDepot.onClick.AddListener(() => Ask(View.Return));
            quit.onClick.AddListener(() => Ask(View.Quit));
            cancel.onClick.AddListener(ShowMenu);
            confirm.onClick.AddListener(Confirm);
            retry.onClick.AddListener(() => expedition.RetryMenuSave());
        }

        private void OnEnable() => GameText.Changed += Render;
        private void OnDisable() => GameText.Changed -= Render;

        private void Update()
        {
            if (blockInput == null)
                return;
            if (closedFrame >= 0 && closedFrame != Time.frameCount)
            {
                closedFrame = -1;
                blockInput(false);
                RestoreSceneControls();
            }
            if (view is View.Return or View.Quit && presentedStatus != SaveStatus())
            {
                Render();
                if (quitQueued && !presentedStatus.Busy && !presentedStatus.Failed)
                    CompleteQuit();
            }
            Keyboard keyboard = Keyboard.current;
            if (!Application.isFocused || keyboard == null || view == View.Settings)
                return;
            HandleMenuKeys(keyboard.qKey.wasPressedThisFrame, keyboard.escapeKey.wasPressedThisFrame);
        }

        private void HandleMenuKeys(bool shortcutPressed, bool escapePressed)
        {
            // 迷宮本身優先處理 Esc 取消。只有一般探索時才由這裡開啟主選單。
            if (!IsOpen && (shortcutPressed || (escapePressed && expedition != null && expedition.CanOpenMenuWithEscape)))
                Open();
            else if (IsOpen && escapePressed)
            {
                if (view == View.Menu)
                    Close();
                else
                    ShowMenu();
            }
        }

        // 先鎖住新的探索指令。已開始的回合繼續播放及存檔，選單本身不送出行動。
        private void Open()
        {
            if (blockInput == null || IsOpen || (expedition != null && expedition.ResultInterruptsMenu))
                return;
            blockInput(true);
            for (int i = 0; i < blockedCanvases.Length; i++)
            {
                originalInteractability[i] = blockedCanvases[i].interactable;
                blockedCanvases[i].interactable = false;
            }
            ShowMenu();
        }

        private void RestoreSceneControls()
        {
            for (int i = 0; i < blockedCanvases.Length; i++)
                blockedCanvases[i].interactable = originalInteractability[i];
        }

        private void Close()
        {
            view = View.Closed;
            closedFrame = Time.frameCount;
            Render();
            open.Select();
        }

        private void ShowMenu()
        {
            error = null;
            quitQueued = false;
            view = View.Menu;
            Render();
            resume.Select();
        }

        private void OpenSettings()
        {
            view = View.Settings;
            Render();
            settingsPanel.Open(ShowMenu);
        }

        private void Ask(View next)
        {
            view = next;
            error = null;
            quitQueued = false;
            Render();
            cancel.Select();
        }

        private (bool Busy, bool Failed) SaveStatus() => expedition == null ? default :
            (expedition.MenuTurnBusy, expedition.MenuSaveFailed);

        private void Confirm()
        {
            var (busy, failed) = SaveStatus();
            if (failed)
                return;
            if (view == View.Quit)
            {
                if (busy)
                {
                    quitQueued = true;
                    Render();
                }
                else
                    CompleteQuit();
                return;
            }
            if (view != View.Return || busy)
                return;
            string dispatchId = null;
            if (expedition != null && !expedition.IsOrientation && !TryAbandon(out dispatchId))
            {
                error = GameText.Get("fieldMenu.abandonFailed", "The dispatch could not be settled. Try again or cancel.");
                Render();
                cancel.Select();
                return;
            }
            CampaignFlow.ReturnFromDispatch(dispatchId);
        }

        private void CompleteQuit()
        {
            // 退回編輯器的測試環境仍可繼續操作選單。桌面版在最後一回合寫入後結束。
            quitQueued = false;
            Application.Quit();
            Render();
        }

        // 確認放棄且結算存檔成功後，才把這趟出勤交給據點迎接流程。
        private bool TryAbandon(out string dispatchId)
        {
            dispatchId = null;
            if (CampaignFlow.Store.Read(out CampaignProgress progress) != CheckpointStatus.Ready || progress.profileId != profileId)
                return false;
            if (!progress.HasDispatch)
                return true;

            string settledDispatch = null;
            CampaignChange result = CampaignFlow.Store.Update(profileId, current =>
            {
                if (!CampaignDispatchSave.Abandon(current))
                    return false;
                settledDispatch = current.settledDispatch;
                return true;
            });
            if (result != CampaignChange.Applied)
                return false;
            dispatchId = settledDispatch;
            return true;
        }

        private void Render()
        {
            if (blockInput == null)
                return;
            open.gameObject.SetActive(view == View.Closed);
            SetLabel(open, expedition == null ? GameText.Get("menu.title", "Menu") :
                GameText.Get("fieldMenu.openWithEscape", "Menu [Esc]"));
            bool main = view == View.Menu;
            bool question = view is View.Quit or View.Return;
            shade.SetActive(view != View.Closed);
            panel.SetActive(main || question);
            if (!main && !question)
                return;
            resume.gameObject.SetActive(main);
            settings.gameObject.SetActive(main);
            returnToDepot.gameObject.SetActive(main);
            quit.gameObject.SetActive(main);
            cancel.gameObject.SetActive(question);
            confirm.gameObject.SetActive(question);
            bodyScroll.gameObject.SetActive(question);
            presentedStatus = SaveStatus();
            retry.gameObject.SetActive(question && presentedStatus.Failed);
            confirm.interactable = !presentedStatus.Failed && !quitQueued && (view == View.Quit || !presentedStatus.Busy);
            string returnLabel = GameText.Get("fieldMenu.return", "Return to depot");
            string quitLabel = GameText.Get("menu.quit", "Quit game");
            heading.text = main ? GameText.Get("menu.title", "Menu") : view == View.Return ? returnLabel : quitLabel;
            SetLabel(resume, GameText.Get("menu.continue", "Continue game"));
            SetLabel(settings, GameText.Get("settings.title", "Settings"));
            SetLabel(returnToDepot, returnLabel);
            SetLabel(quit, quitLabel);
            SetLabel(cancel, GameText.Ui("Cancel"));
            SetLabel(confirm, heading.text);
            SetLabel(retry, GameText.Get("mouse.retry", "Retry save"));
            if (!question)
                return;
            string summary = ConfirmationText();
            if (body.text != summary)
            {
                body.text = summary;
                LayoutRebuilder.ForceRebuildLayoutImmediate(bodyScroll.content);
                bodyScroll.verticalNormalizedPosition = 1f;
            }
        }

        private string ConfirmationText()
        {
            if (presentedStatus.Failed)
                return GameText.Get("fieldMenu.saveFailed", "The turn could not be saved. Retry the save or cancel to keep playing.");
            if (presentedStatus.Busy)
                return GameText.Get("fieldMenu.waitSave", "Waiting for the current turn to finish saving.");
            if (error != null)
                return error;
            if (expedition == null || expedition.IsOrientation)
                return view == View.Return
                    ? GameText.Get("fieldMenu.tutorialReturn", "Return to the depot? Start the entry test again from the depot.")
                    : GameText.Get("fieldMenu.tutorialQuit", "Quit the game? The entry test will start from the beginning next time.");
            if (view == View.Quit)
                return GameText.Get("fieldMenu.expeditionQuit", "Quit the game? Continue from the last completed turn next time.");
            if (CampaignFlow.Store.Read(out CampaignProgress progress) != CheckpointStatus.Ready ||
                progress.profileId != profileId || progress.ActiveRun() is not ExpeditionState active)
                return GameText.Get("fieldMenu.returnPrompt", "Return to the depot?");

            string warning = GameText.Get("fieldMenu.abandonPrompt", "Returning ends the current dispatch as a defeat.");
            if (active.hasTrialDrink)
                warning += "\n" + ResearchSamples.RecoveryNotice;
            string[] items = CampaignRules.DispatchLosses(progress, active)
                .Select(entry => entry.Item.Label + " · " + CampaignRules.DispatchLossLabel(entry.Outcome)).ToArray();
            return items.Length == 0 ? warning : warning + "\n\n" + string.Join("\n", items);
        }

        private static void SetLabel(Button button, string value) => button.GetComponentInChildren<Text>(true).text = value;
    }
}
