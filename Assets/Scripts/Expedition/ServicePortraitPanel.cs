using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed class ServicePortraitPanel : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private Image portrait;
        [SerializeField] private Text speaker;
        [SerializeField] private Text line;
        [SerializeField] private Text prompt;
        private Action advance;

        public void Present(ServiceDialogue dialogue, int index, Action next)
        {
            Present(dialogue.portrait, dialogue.Speaker, dialogue.Line(index), next);
        }

        public void Present(Sprite image, string name, string message, Action next)
        {
            portrait.sprite = image;
            portrait.raycastTarget = next != null;
            speaker.text = name;
            line.text = message;
            prompt.text = next == null ? "" : GameText.Get("service.nextLine", "Click portrait to continue");
            advance = next;
            gameObject.SetActive(true);
        }

        public void Hide()
        {
            advance = null;
            gameObject.SetActive(false);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                advance?.Invoke();
        }
    }
}
