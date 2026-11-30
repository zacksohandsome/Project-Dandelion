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
        private const int LogRows = 6;
        private readonly Queue<ExpeditionEvent> feedbackQueue = new();
        private Coroutine feedbackPlayback;
        private GameObject feedbackPulse;
        private bool fastFeedback;
        private int logOffset;
        private int chainCuesPending;

        private float CueSeconds => fastFeedback ? .045f : .15f;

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
            text.text = entry.damage > 0 ? $"−{entry.damage}  ×{entry.multiplier:0.##}" : entry.label;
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
                int maxOffset = Mathf.Max(0, (turns.State.recentEvents?.Count ?? 0) - LogRows);
                if (keyboard.upArrowKey.wasPressedThisFrame)
                    logOffset = Mathf.Min(maxOffset, logOffset + LogRows);
                if (keyboard.downArrowKey.wasPressedThisFrame)
                    logOffset = Mathf.Max(0, logOffset - LogRows);
                RenderLog();
                return true;
            }
            if (cargoOpen || map != null || aimed)
                return false;
            if (keyboard.f2Key.wasPressedThisFrame)
            {
                ToggleFeedbackSpeed();
                history.text = fastFeedback ? "Combat feedback · Fast" : "Combat feedback · Normal";
                return true;
            }
            if (!keyboard.lKey.wasPressedThisFrame)
                return false;
            OpenCombatLog();
            return true;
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
            logOffset = 0;
            RenderLog();
        }

        private void RenderLog()
        {
            List<ExpeditionEvent> log = turns.State.recentEvents;
            var text = new StringBuilder("Combat log\n\n");
            int end = Mathf.Max(0, (log?.Count ?? 0) - logOffset);
            int start = Mathf.Max(0, end - LogRows);
            if (end == 0)
                text.Append("No events this dispatch.");
            for (int index = start; index < end; index++)
            {
                ExpeditionEvent entry = log[index];
                text.AppendLine($"T{entry.turn}   {entry.Description}");
            }
            menuText.text = text.ToString().TrimEnd();
            guidance.text = $"↑ older  •  ↓ newer  •  L / Esc close  •  Feedback {(fastFeedback ? "Fast" : "Normal")}";
        }
    }
}
