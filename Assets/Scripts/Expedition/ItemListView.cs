using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed class ItemListView : MonoBehaviour
    {
        public readonly struct Entry
        {
            public readonly string Label;
            public readonly string Note;
            public readonly Sprite Icon;
            public readonly bool IsSection;
            public readonly bool RightNote;
            public readonly Color? TextColor;
            public readonly Color? NoteColor;
            public readonly bool WrapLabel;
            public readonly bool IsAction;
            public readonly Action Activate;

            public Entry(string label, string note, Sprite icon, bool isSection = false, bool rightNote = false,
                Color? textColor = null, bool wrapLabel = false, bool isAction = false, Action activate = null, Color? noteColor = null)
            {
                Label = label;
                Note = note;
                Icon = icon;
                IsSection = isSection;
                RightNote = rightNote;
                TextColor = textColor;
                NoteColor = noteColor;
                WrapLabel = wrapLabel;
                IsAction = isAction;
                Activate = activate;
            }
        }

        [SerializeField] private ScrollRect scroll;
        [SerializeField] private Text heading;
        [SerializeField] private ItemListRow rowPrefab;
        [SerializeField, Min(0f)] private float rowHeight;

        private readonly List<ItemListRow> rows = new();
        private int count;
        private int selection = -1;

        public Button SelectedButton => selection < 0 ? null : rows[selection].Button;
        public float ScrollPosition
        {
            get => scroll.verticalNormalizedPosition;
            set
            {
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = Mathf.Clamp01(value);
            }
        }

        public void Show(string title, IReadOnlyList<Entry> entries, int index, Action<int> select, bool listOwnsKeyboard)
        {
            bool wasVisible = gameObject.activeSelf;
            gameObject.SetActive(true);
            if (heading != null)
                heading.text = title;
            count = entries.Count;
            for (int i = 0; i < count; i++)
            {
                if (i == rows.Count)
                {
                    ItemListRow added = Instantiate(rowPrefab, scroll.content);
                    rows.Add(added);
                }
                int entry = i;
                ItemListRow row = rows[i];
                row.Bind(entries[i], select == null ? null : () => select(entry), rowHeight);
                row.gameObject.SetActive(true);
                row.Button.navigation = new Navigation { mode = listOwnsKeyboard ? Navigation.Mode.Automatic : Navigation.Mode.None };
            }
            for (int i = count; i < rows.Count; i++)
                rows[i].gameObject.SetActive(false);

            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            if (!wasVisible)
                scroll.verticalNormalizedPosition = 1f;
            Select(index);
        }

        public void Select(int index)
        {
            selection = index >= 0 && index < count ? index : -1;
            for (int i = 0; i < count; i++)
                rows[i].MarkSelected(i == selection);
            if (selection < 0)
                return;

            RectTransform viewport = scroll.viewport;
            float hiddenHeight = scroll.content.rect.height - viewport.rect.height;
            if (hiddenHeight <= 0f)
                return;
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, rows[selection].transform);
            float delta = bounds.max.y > viewport.rect.yMax ? bounds.max.y - viewport.rect.yMax :
                Mathf.Min(0f, bounds.min.y - viewport.rect.yMin);
            if (!Mathf.Approximately(delta, 0f))
                scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + delta / hiddenHeight);
        }

        public bool FocusSelection()
        {
            EventSystem events = EventSystem.current;
            if (!gameObject.activeInHierarchy || events == null || SelectedButton == null)
                return false;
            events.SetSelectedGameObject(SelectedButton.gameObject);
            return true;
        }

        public void Hide()
        {
            gameObject.SetActive(false);
            selection = -1;
        }

        public void ScrollToLatest() => scroll.verticalNormalizedPosition = 0f;

        public void ScrollRows(int step)
        {
            float hiddenHeight = scroll.content.rect.height - scroll.viewport.rect.height;
            if (hiddenHeight > 0f && count > 0)
                scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition - step * scroll.content.rect.height / (count * hiddenHeight));
        }
    }
}
