using System.Collections.Generic;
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
                marker.gameObject.SetActive(true);
            }
            for (int index = displayed; index < visibleBags.Count; index++)
                visibleBags[index].gameObject.SetActive(false);
        }
    }
}
