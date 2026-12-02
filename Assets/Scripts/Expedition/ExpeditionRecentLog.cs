using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed class ExpeditionRecentLog : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Text heading;
        [SerializeField] private Text[] labels;
        [SerializeField] private Image[] icons;
        private Canvas canvas;

        public Button Button => button;

        private void Awake() => canvas = GetComponentInParent<Canvas>();

        public void Present(IReadOnlyList<ExpeditionEvent> events)
        {
            gameObject.SetActive(true);
            heading.text = GameText.Ui("Combat log") + "  [L]";
            ItemCatalog catalog = ItemCatalog.Current;
            int count = events?.Count ?? 0;
            int first = Mathf.Max(0, count - labels.Length);
            for (int i = 0; i < labels.Length; i++)
            {
                int index = first + i;
                ExpeditionEvent entry = index < count ? events[index] : null;
                labels[i].text = entry == null ? "" : entry.Description;
                ItemCatalog.ShowIcon(icons[i], entry == null || catalog == null ? null : entry.item.Icon(catalog));
            }
            if (count == 0 && labels.Length > 0)
                labels[0].text = GameText.Ui("No events this dispatch.");
        }

        public bool Contains(Vector2 position) => gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, position, canvas.worldCamera);
    }
}
