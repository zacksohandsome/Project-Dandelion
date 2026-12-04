using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Dandelion.Expedition
{
    public sealed partial class ExpeditionController
    {
        [SerializeField] private SpriteRenderer lootBagMarker;
        private readonly List<SpriteRenderer> visibleBags = new();

        private void RefreshGroundBags()
        {
            if (lootBagMarker == null)
                return;
            ExpeditionBoard board = turns.Board;
            int displayed = 0;
            foreach (Vector2Int cell in turns.GroundLootCells())
            {
                if (turns.UsesRoomExploration && !board.IsDiscovered(turns.Current, cell))
                    continue;
                if (displayed == visibleBags.Count)
                    visibleBags.Add(Instantiate(lootBagMarker, board.transform));
                SpriteRenderer marker = visibleBags[displayed++];
                marker.transform.SetParent(board.transform, false);
                marker.transform.position = board.Center(cell);
                CargoKind? potion = turns.Current.groundCargo?.Find(item => item.cell == cell &&
                    item.stack?.kind is CargoKind.RecoveryPotion or CargoKind.CounterfeitRecoveryPotion)?.stack.kind;
                potion ??= turns.GroundLootAt(cell).Where(offer => offer.Item.type == ExpeditionItemType.Material)
                    .Select(offer => (CargoKind?)offer.Item.itemId)
                    .FirstOrDefault(kind => kind is CargoKind.RecoveryPotion or CargoKind.CounterfeitRecoveryPotion);
                Sprite icon = potion.HasValue ? ItemCatalog.Current.Icon(potion.Value) : null;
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
