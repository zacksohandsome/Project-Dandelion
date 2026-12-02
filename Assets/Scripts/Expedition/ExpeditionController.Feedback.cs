using System.Collections;
using System.Collections.Generic;
using System.Text;
using Dandelion.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        private const string FeedbackPreference = "Dandelion.Expedition.FastFeedback";
        [SerializeField] private ItemListView logList;
        [SerializeField] private ExpeditionRecentLog recentLog;
        [SerializeField] private Image historyItemIcon;
        [SerializeField] private Vector2 logMenuSize = new(760f, 550f);
        [SerializeField, Min(0f)] private float floorArrivalPause = .45f;
        private readonly Queue<ExpeditionEvent> feedbackQueue = new();
        private Coroutine feedbackPlayback;
        private Coroutine floorTransition;
        private GameObject feedbackPulse;
        private bool fastFeedback;
        private int chainCuesPending;
        private float historyStart;

        private float CueSeconds => fastFeedback ? .045f : .15f;

        private IEnumerator PresentFloorTransition(ExpeditionBoard previousBoard, ExpeditionEvent[] events)
        {
            mousePath.Clear();
            holdUntilReleased = true;
            acquiringDirection = false;
            player.position = previousBoard.Center(previousBoard.Exit);
            ExpeditionActorMotion actor = player.GetComponentInChildren<ExpeditionActorMotion>();
            foreach (ExpeditionEvent entry in events)
                if (actor != null && entry.cue == RoomCue.Move && entry.cell == previousBoard.Exit)
                    actor.Present(entry.motion, entry.direction, fastFeedback);
            int exitCue = (int)RoomCue.Exit;
            if (roomAudio != null && exitCue < roomClips.Length && roomClips[exitCue] != null)
                roomAudio.PlayOneShot(roomClips[exitCue]);
            yield return new WaitForSecondsRealtime(floorArrivalPause);
            floorTransition = null;
            Refresh();
        }

        private void QueueFeedback(ExpeditionEvent[] events)
        {
            foreach (ExpeditionEvent entry in events)
            {
                feedbackQueue.Enqueue(entry);
                if (IsChainCue(entry))
                    chainCuesPending++;
            }
            if (feedbackPlayback == null && feedbackQueue.Count > 0)
                feedbackPlayback = StartCoroutine(PlayFeedback());
        }

        private IEnumerator PlayFeedback()
        {
            while (feedbackQueue.TryDequeue(out ExpeditionEvent entry))
            {
                int index = (int)entry.cue;
                if (!entry.silent && roomAudio != null && index < roomClips.Length && roomClips[index] != null)
                    roomAudio.PlayOneShot(roomClips[index]);
                bool isChain = IsChainCue(entry);
                bool pulse = (isChain || entry.damage > 0 || entry.cue == RoomCue.Evade) && ShowPulse(entry);
                float motionSeconds = PresentActorMotion(entry);
                float duration = pulse ? CueSeconds : (fastFeedback ? .018f : .055f);
                yield return new WaitForSecondsRealtime(Mathf.Max(duration, motionSeconds));
                RemovePulse();
                if (isChain)
                    chainCuesPending--;
            }
            feedbackPlayback = null;
        }

        private static bool IsChainCue(ExpeditionEvent entry) =>
            entry.cue is RoomCue.Box or RoomCue.Switch or RoomCue.Plate or RoomCue.Trap || entry.multiplier > 1f;

        private float PresentActorMotion(ExpeditionEvent entry)
        {
            if (entry.motion == ActorMotion.None || entry.floor != turns.State.floor)
                return 0f;
            if (entry.actorIndex >= turns.Board.Enemies.Length)
                return 0f;
            ExpeditionActorMotion actor = entry.actorIndex < 0 ? player.GetComponentInChildren<ExpeditionActorMotion>() :
                turns.Board.Enemies[entry.actorIndex].actor.GetComponentInChildren<ExpeditionActorMotion>();
            return actor == null ? 0f : actor.Present(entry.motion, entry.direction, fastFeedback);
        }

        private bool ShowPulse(ExpeditionEvent entry)
        {
            if (worldCamera == null || entry.floor != turns.State.floor || fieldPanel != FieldPanel.None || map != null ||
                cargoOpen || !turns.Board.IsDiscovered(turns.Current, entry.cell))
                return false;
            Vector3 screen = worldCamera.WorldToScreenPoint(turns.Board.Center(entry.cell));
            if (screen.x < 0 || screen.x > Screen.width || screen.y < Screen.height * .15f || screen.y > Screen.height * .92f)
                return false;
            Canvas canvas = guidance.GetComponentInParent<Canvas>();
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, screen,
                canvas.worldCamera, out Vector2 point))
                return false;

            feedbackPulse = new GameObject("Combat feedback", typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)feedbackPulse.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchoredPosition = point + Vector2.up * 20f;
            rect.sizeDelta = new Vector2(220f, 30f);
            Text text = feedbackPulse.GetComponent<Text>();
            text.font = guidance.font;
            text.fontSize = 20;
            text.fontStyle = FontStyle.Bold;
            text.color = entry.damage > 0 ? new Color(1f, .60f, .40f) : new Color(.74f, .94f, .93f);
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.text = entry.damage > 0 ? $"−{entry.damage}  ×{entry.multiplier:0.##}" : entry.DisplayLabel;
            var outline = feedbackPulse.AddComponent<Outline>();
            outline.effectColor = new Color(.04f, .05f, .07f, .9f);
            outline.effectDistance = new Vector2(1.3f, -1.3f);
            return true;
        }

        private void RemovePulse()
        {
            if (feedbackPulse != null)
                Destroy(feedbackPulse);
            feedbackPulse = null;
        }

        private void ClearFeedback()
        {
            if (floorTransition != null)
                StopCoroutine(floorTransition);
            floorTransition = null;
            if (feedbackPlayback != null)
                StopCoroutine(feedbackPlayback);
            feedbackPlayback = null;
            feedbackQueue.Clear();
            chainCuesPending = 0;
            RemovePulse();
        }

        private bool UpdateLogInput(Keyboard keyboard)
        {
            if (fieldPanel == FieldPanel.Log)
            {
                int step = GridKeyboard.MenuStep(keyboard);
                if (step != 0 && logList != null)
                    logList.ScrollRows(step);
                return true;
            }
            if (cargoOpen || map != null || aimed)
                return false;
            if (keyboard.f2Key.wasPressedThisFrame)
            {
                ToggleFeedbackSpeed();
                SetHistoryItemIcon(null);
                history.text = GameText.Get("field.feedback", "Combat feedback · {0}", GameText.Ui(fastFeedback ? "Fast" : "Normal"));
                return true;
            }
            if (!keyboard.lKey.wasPressedThisFrame)
                return false;
            ToggleCombatLog();
            return true;
        }

        private void ToggleCombatLog()
        {
            if (fieldPanel == FieldPanel.Log)
            {
                CloseFieldPanel();
                Refresh();
                return;
            }
            if (inMenu || pendingSave || cargoOpen || map != null || aimed || fieldPanel != FieldPanel.None)
                return;
            OpenCombatLog();
        }

        private void ToggleFeedbackSpeed()
        {
            fastFeedback = !fastFeedback;
            PlayerPrefs.SetInt(FeedbackPreference, fastFeedback ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void OpenCombatLog()
        {
            OpenFieldPanel(FieldPanel.Log);
            if (evacuationPanel != null)
                evacuationPanel.Hide();
            if (logList != null)
                ((RectTransform)menu.transform).sizeDelta = logMenuSize;
            RenderLog();
            if (logList != null && logList.gameObject.activeSelf)
                logList.ScrollToLatest();
        }

        private void RenderLog()
        {
            List<ExpeditionEvent> log = turns.State.recentEvents;
            var text = new StringBuilder(GameText.Ui("Combat log") + "\n\n");
            int end = log?.Count ?? 0;
            if (logList != null && end > 0)
            {
                var rows = new ItemListView.Entry[end];
                ItemCatalog catalog = ItemCatalog.Current;
                for (int index = 0; index < end; index++)
                {
                    ExpeditionEvent entry = log[index];
                    rows[index] = new ItemListView.Entry(entry.Description,
                        GameText.Get("field.eventTurn", "Turn {0}", entry.turn), catalog == null ? null : entry.item.Icon(catalog));
                }
                menuText.text = "";
                logList.Show(GameText.Ui("Combat log"), rows, -1, null, false);
            }
            else
            {
                if (logList != null)
                    logList.Hide();
                if (end == 0)
                    text.Append(GameText.Ui("No events this dispatch."));
                for (int index = Mathf.Max(0, end - 6); index < end; index++)
                    text.AppendLine($"T{log[index].turn}   {log[index].Description}");
                menuText.text = text.ToString().TrimEnd();
            }
            guidance.text = GameText.Get("field.logControls", "W / ↑ older  •  S / ↓ newer  •  L / Esc close  •  Feedback {0}", GameText.Ui(fastFeedback ? "Fast" : "Normal"));
        }

        private void RefreshItemNotice(ExpeditionState state)
        {
            SetHistoryItemIcon(null);
            if (state.result != ExpeditionResult.Exploring || state.recentEvents == null)
                return;
            ExpeditionEvent entry = state.recentEvents.FindLast(e => e.turn == state.turn && e.item.HasItem);
            if (entry == null)
                return;
            history.text = entry.Description;
            ItemCatalog catalog = ItemCatalog.Current;
            if (catalog != null)
                SetHistoryItemIcon(entry.item.Icon(catalog));
        }

        private void SetHistoryItemIcon(Sprite sprite)
        {
            if (historyItemIcon == null)
                return;
            ItemCatalog.ShowIcon(historyItemIcon, sprite);
            Vector2 left = history.rectTransform.offsetMin;
            left.x = historyStart + (sprite != null ? historyItemIcon.rectTransform.rect.width + 7f : 0f);
            history.rectTransform.offsetMin = left;
        }
    }
}
