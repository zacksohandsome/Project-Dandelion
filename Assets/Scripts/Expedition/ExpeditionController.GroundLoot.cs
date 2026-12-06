using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        [SerializeField] private SpriteRenderer lootBagMarker;
        [SerializeField] private Sprite groundVoucherIcon;
        private readonly List<SpriteRenderer> visibleBags = new();

        private void RefreshGroundBags()
        {
            if (lootBagMarker == null)
                return;
            ExpeditionBoard board = turns.Board;
            int displayed = 0;
            foreach (Vector2Int cell in turns.GroundLootCells())
            {
                // 門口外露格與已探索格一樣可顯示掉落物，仍被迷霧覆蓋的格子繼續隱藏。
                if (turns.UsesRoomExploration && !board.IsVisible(turns.Current, cell))
                    continue;
                if (displayed == visibleBags.Count)
                    visibleBags.Add(Instantiate(lootBagMarker, board.transform));
                SpriteRenderer marker = visibleBags[displayed++];
                marker.transform.SetParent(board.transform, false);
                marker.transform.position = board.Center(cell);
                using var offers = turns.GroundLootAt(cell).GetEnumerator();
                Sprite icon = null;
                if (offers.MoveNext())
                {
                    ExpeditionTurns.FieldPickup single = offers.Current;
                    if (!offers.MoveNext())
                        icon = PickupIcon(single.Kind, single.Item);
                }
                marker.sprite = icon != null ? icon : lootBagMarker.sprite;
                marker.transform.localScale = icon != null
                    ? Vector3.one * (.58f / Mathf.Max(icon.bounds.size.x, icon.bounds.size.y))
                    : lootBagMarker.transform.localScale;
                marker.gameObject.SetActive(true);
            }
            for (int index = displayed; index < visibleBags.Count; index++)
                visibleBags[index].gameObject.SetActive(false);
        }
    }
}
