using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed class ServicePortraitPanel : MonoBehaviour
    {
        private Image portrait;
        private Text speaker;
        private Text line;

        public static ServicePortraitPanel Create(Transform parent, Font font, Vector2 min, Vector2 max)
        {
            RectTransform card = Region("Service portrait", parent, min, max);
            var panel = card.gameObject.AddComponent<ServicePortraitPanel>();
            Image background = card.gameObject.AddComponent<Image>();
            background.color = new Color(.075f, .125f, .14f, 1f);
            background.raycastTarget = false;

            RectTransform frame = Region("Portrait frame", card, new Vector2(.025f, .075f), new Vector2(.36f, .925f));
            Image plate = frame.gameObject.AddComponent<Image>();
            plate.color = new Color(.041f, .07f, .088f);
            plate.raycastTarget = false;
            panel.portrait = Region("Portrait image", frame, new Vector2(.04f, .02f), new Vector2(.96f, .98f)).gameObject.AddComponent<Image>();
            panel.portrait.raycastTarget = false;
            panel.portrait.preserveAspect = true;

            panel.speaker = Label("Speaker", card, font, 19, new Vector2(.40f, .64f), new Vector2(.96f, .91f), true);
            panel.line = Label("Dialogue", card, font, 16, new Vector2(.40f, .10f), new Vector2(.96f, .60f), false);
            card.gameObject.SetActive(false);
            return panel;
        }

        public void Present(ServiceDialogue dialogue, bool firstVisit)
        {
            if (dialogue == null || dialogue.portrait == null)
            {
                gameObject.SetActive(false);
                return;
            }
            portrait.sprite = dialogue.portrait;
            speaker.text = dialogue.speaker;
            line.text = firstVisit ? dialogue.introduction : dialogue.greeting;
            gameObject.SetActive(true);
        }

        private static RectTransform Region(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var child = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)child.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static Text Label(string name, RectTransform parent, Font font, int size, Vector2 min, Vector2 max, bool heading)
        {
            Text label = Region(name, parent, min, max).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 12;
            label.resizeTextMaxSize = size;
            label.color = heading ? new Color(.99f, .78f, .42f) : new Color(.83f, .91f, .92f);
            label.fontStyle = heading ? FontStyle.Bold : FontStyle.Normal;
            label.alignment = heading ? TextAnchor.MiddleLeft : TextAnchor.UpperLeft;
            label.raycastTarget = false;
            return label;
        }
    }
}
