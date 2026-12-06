using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed class ItemListRow : MonoBehaviour, ISelectHandler
    {
        [SerializeField] private Button button;
        [SerializeField] private Image icon;
        [SerializeField] private Text itemName;
        [SerializeField] private Text note;
        [SerializeField] private GameObject marker;

        private Action selected;
        private Action clicked;
        private float defaultHeight;
        private Color defaultColor;
        private Color defaultNoteColor;
        private int defaultNoteSize;
        private FontStyle defaultNoteStyle;
        private bool defaultNoteBestFit;
        private HorizontalWrapMode defaultLabelWrap;
        private (Vector2 Min, Vector2 Max, Vector2 Low, Vector2 High) nameLayout;
        private (Vector2 Min, Vector2 Max, Vector2 Low, Vector2 High) noteLayout;
        private TextAnchor nameAlignment;
        private TextAnchor noteAlignment;
        public Button Button => button;

        private void Awake()
        {
            defaultHeight = GetComponent<LayoutElement>().preferredHeight;
            defaultColor = itemName.color;
            defaultNoteColor = note.color;
            defaultNoteSize = note.fontSize;
            defaultNoteStyle = note.fontStyle;
            defaultNoteBestFit = note.resizeTextForBestFit;
            defaultLabelWrap = itemName.horizontalOverflow;
            nameLayout = Bounds(itemName.rectTransform);
            noteLayout = Bounds(note.rectTransform);
            nameAlignment = itemName.alignment;
            noteAlignment = note.alignment;
            button.onClick.AddListener(() => clicked?.Invoke());
        }

        internal void Bind(ItemListView.Entry entry, Action onSelected, float rowHeight)
        {
            itemName.text = entry.Label;
            note.text = entry.Note;
            if (entry.RightNote)
            {
                float noteWidth = entry.WrapLabel ? 128f : 107f;
                Place(itemName.rectTransform, (Vector2.zero, Vector2.one, new Vector2(56f, 3f), new Vector2(-noteWidth - 5f, -3f)));
                Place(note.rectTransform, (Vector2.right, Vector2.one, new Vector2(-noteWidth, 3f), new Vector2(-13f, -3f)));
                itemName.alignment = TextAnchor.MiddleLeft;
                note.alignment = TextAnchor.MiddleRight;
            }
            else
            {
                Place(itemName.rectTransform, nameLayout);
                Place(note.rectTransform, noteLayout);
                itemName.alignment = nameAlignment;
                note.alignment = noteAlignment;
            }
            ItemCatalog.ShowIcon(icon, entry.Icon);
            itemName.horizontalOverflow = entry.WrapLabel ? HorizontalWrapMode.Wrap : defaultLabelWrap;
            itemName.color = entry.TextColor ?? (entry.IsSection ? new Color(1f, .80f, .43f) : defaultColor);
            bool actionLabel = entry.IsAction && !string.IsNullOrEmpty(entry.Note);
            note.fontSize = actionLabel ? 18 : defaultNoteSize;
            note.fontStyle = actionLabel ? FontStyle.Bold : defaultNoteStyle;
            note.resizeTextForBestFit = !actionLabel && defaultNoteBestFit;
            note.color = entry.NoteColor ?? entry.TextColor ??
                (actionLabel && entry.Activate != null ? new Color(.70f, .91f, .87f) : defaultNoteColor);
            button.interactable = !entry.IsSection && (!entry.IsAction || entry.Activate != null);
            // 成長頁在點擊或送出時才扣資源，移動鍵盤焦點只會反白。
            selected = entry.IsSection || entry.IsAction ? null : onSelected;
            clicked = entry.IsSection ? null : entry.IsAction ? entry.Activate : onSelected;
            float height = rowHeight > 0f ? rowHeight : defaultHeight;
            GetComponent<LayoutElement>().preferredHeight = entry.IsSection ? Mathf.Min(34f, height) : height;
        }

        private static (Vector2, Vector2, Vector2, Vector2) Bounds(RectTransform rect) =>
            (rect.anchorMin, rect.anchorMax, rect.offsetMin, rect.offsetMax);

        private static void Place(RectTransform rect, (Vector2 Min, Vector2 Max, Vector2 Low, Vector2 High) layout)
        {
            rect.anchorMin = layout.Min;
            rect.anchorMax = layout.Max;
            rect.offsetMin = layout.Low;
            rect.offsetMax = layout.High;
        }

        internal void MarkSelected(bool value) => marker.SetActive(value);

        public void OnSelect(BaseEventData eventData) => selected?.Invoke();
    }
}
