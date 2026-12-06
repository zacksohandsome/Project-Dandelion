using System.Collections.Generic;
using System.Linq;
using System.Text;
using Dandelion.Expedition;
using Dandelion.Prototype;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Campaign
{
    public sealed partial class CampaignPanel
    {
        [SerializeField] private ItemListView departureItems;
        [SerializeField] private ItemListView expansionCosts;
        [SerializeField] private GameObject attackPreviewModal;
        [SerializeField] private Text attackPreviewTitle;
        [SerializeField] private Text attackPreview;
        [SerializeField] private Button attackPreviewClose;
        [SerializeField] private Button attackPreviewRotate;
        private Gear previewWeapon;
        private GameObject previewPreviousSelection;
        private float previewListScroll;
        private float previewPackScroll;
        [SerializeField] private AttackPattern unarmedPattern;
        private int previewDirection;

        private static readonly Vector2Int[] PreviewDirections =
        {
            Vector2Int.up, Vector2Int.one, Vector2Int.right, new(1, -1),
            Vector2Int.down, -Vector2Int.one, Vector2Int.left, new(-1, 1)
        };
        private static readonly string[] DirectionArrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };

        private string AttackPreviewText(Gear weapon)
        {
            AttackPattern pattern = weapon == null ? unarmedPattern : ItemCatalog.Current.Pattern(weapon.kind);
            if (pattern == null)
                pattern = unarmedPattern;
            Vector2Int direction = PreviewDirections[previewDirection];
            string heading = GameText.Get("depot.attackPreview", "Attack pattern · {0} {1}",
                weapon.ColoredName, DirectionArrows[previewDirection]);
            ItemCatalog.GearBalance balance = weapon == null ? null : ItemCatalog.Current.Balance(weapon.kind);
            bool timed = balance?.timedTrapDamage > 0;
            if (pattern == null && !timed)
                return heading;
            var cells = new HashSet<Vector2Int>(timed
                ? ExpeditionTurns.TimedTrapCells(weapon.kind, direction, blocks: null) : pattern.Offsets(direction));
            bool hitsPlayer = timed && cells.Contains(Vector2Int.zero);
            cells.Add(Vector2Int.zero);
            var text = new StringBuilder(heading);
            int minX = cells.Min(cell => cell.x);
            int maxX = cells.Max(cell => cell.x);
            int minY = cells.Min(cell => cell.y);
            int maxY = cells.Max(cell => cell.y);
            for (int y = maxY; y >= minY; y--)
            {
                text.Append('\n');
                for (int x = minX; x <= maxX; x++)
                {
                    var cell = new Vector2Int(x, y);
                    text.Append(cell == Vector2Int.zero ? (hitsPlayer ? "<color=#ff9b82>●</color> " : "<color=#ffd38a>●</color> ") :
                        timed && cell == direction ? "<color=#ffd38a>◆</color> " :
                        cells.Contains(cell) ? "<color=#79eed2>■</color> " : "<color=#65808a>□</color> ");
                }
            }
            if (timed)
                text.Append('\n').Append(GameText.Get("warehouse.timedAttack", "◆ Adjacent tile · {0}-turn delay.",
                    Mathf.Clamp(balance.timedTrapDelay, 1, 6)));
            if (hitsPlayer)
                text.Append('\n').Append(GameText.Get("warehouse.stampHitsOrigin", "● Blast reaches your starting tile."));
            return text.ToString();
        }

        private void BindAttackPreview()
        {
            if (attackPreviewModal == null)
                return;
            attackPreviewRotate.onClick.AddListener(() =>
            {
                previewDirection = (previewDirection + 1) % PreviewDirections.Length;
                RenderAttackPreview();
            });
            attackPreviewClose.onClick.AddListener(CloseAttackPreview);
        }

        private Command AttackPreviewCommand(Gear weapon) =>
            new(GameText.Get("warehouse.viewAttackRange", "View attack range"), () => OpenAttackPreview(weapon));

        // 倉庫與圖鑑傳入選取的武器。彈窗獨立更新方向，底下的清單和捲動位置留在原處。
        private void OpenAttackPreview(Gear weapon)
        {
            if (attackPreviewModal == null || weapon?.Slot != GearSlot.Weapon)
                return;
            previewWeapon = weapon;
            previewDirection = 0;
            var events = UnityEngine.EventSystems.EventSystem.current;
            previewPreviousSelection = events == null ? null : events.currentSelectedGameObject;
            previewListScroll = itemList == null ? 1f : itemList.ScrollPosition;
            previewPackScroll = draftPackList == null ? 1f : draftPackList.ScrollPosition;
            RenderAttackPreview();
            attackPreviewModal.SetActive(true);
            attackPreviewRotate.Select();
        }

        private void RenderAttackPreview()
        {
            attackPreviewTitle.text = GameText.Get("warehouse.viewAttackRange", "View attack range");
            attackPreview.text = AttackPreviewText(previewWeapon) + "\n\n" +
                GameText.Get("depot.attackLegend", "● Your position    ■ Tiles hit");
            attackPreviewRotate.GetComponentInChildren<Text>(true).text = GameText.Get("depot.turnAttack", "Turn attack preview");
            attackPreviewClose.GetComponentInChildren<Text>(true).text = GameText.Get("warehouse.closeAttackRange", "Close");
        }

        private void CloseAttackPreview()
        {
            attackPreviewModal.SetActive(false);
            previewWeapon = null;
            var events = UnityEngine.EventSystems.EventSystem.current;
            if (events != null && previewPreviousSelection != null)
                events.SetSelectedGameObject(previewPreviousSelection);
            previewPreviousSelection = null;
            Canvas.ForceUpdateCanvases();
            if (itemList != null)
                itemList.ScrollPosition = previewListScroll;
            if (page == Page.Warehouse && draftPackList != null)
                draftPackList.ScrollPosition = previewPackScroll;
        }

        private void HideDepartureSurfaces()
        {
            if (page != Page.Departure && departureItems != null) departureItems.Hide();
            if (page is not (Page.Training or Page.Expansion) && expansionCosts != null)
                expansionCosts.Hide();
        }
    }
}
