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
        [SerializeField] private Text attackPreview;
        [SerializeField] private AttackPattern unarmedPattern;
        private int previewDirection;

        private static readonly Vector2Int[] PreviewDirections =
        {
            Vector2Int.up, Vector2Int.one, Vector2Int.right, new(1, -1),
            Vector2Int.down, -Vector2Int.one, Vector2Int.left, new(-1, 1)
        };
        private static readonly string[] DirectionArrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };

        private string AttackPreviewText(ExpeditionLoadout loadout)
        {
            AttackPattern pattern = loadout.ResolveAttackPattern(unarmedPattern);
            string heading = GameText.Get("depot.attackPreview", "Attack pattern · {0} {1}",
                loadout.weapon?.ColoredName ?? GameText.Ui("Unarmed"), DirectionArrows[previewDirection]);
            if (pattern == null)
                return heading;
            var cells = new HashSet<Vector2Int>(pattern.Offsets(PreviewDirections[previewDirection]));
            cells.Add(Vector2Int.zero);
            var text = new StringBuilder(heading);
            int minX = cells.Min(cell => cell.x);
            int maxX = cells.Max(cell => cell.x);
            int minY = cells.Min(cell => cell.y);
            for (int y = cells.Max(cell => cell.y); y >= minY; y--)
            {
                text.Append('\n');
                for (int x = minX; x <= maxX; x++)
                {
                    var cell = new Vector2Int(x, y);
                    text.Append(cell == Vector2Int.zero ? "<color=#ffd38a>●</color> " :
                        cells.Contains(cell) ? "<color=#79eed2>■</color> " : "<color=#65808a>□</color> ");
                }
            }
            return text.ToString();
        }

        private void RenderAttackPreview()
        {
            Show(GameText.Get("depot.attackOpen", "Attack range preview"),
                AttackPreviewText(progress.PrepareLoadout()) + "\n\n" +
                    GameText.Get("depot.attackLegend", "● Your position    ■ Tiles hit"),
                new Command(GameText.Get("depot.turnAttack", "Turn attack preview"),
                    () => { previewDirection = (previewDirection + 1) % PreviewDirections.Length; Render(); }),
                new Command(GameText.Get("service.back", "Back to service"), () => Navigate(attackPreviewFrom)));
        }

        private void HideDepartureSurfaces()
        {
            if (page != Page.Departure)
            {
                if (departureItems != null) departureItems.Hide();
                if (attackPreview != null) attackPreview.gameObject.SetActive(false);
            }
            if (page is not (Page.Expansion or Page.Pockets) && expansionCosts != null)
                expansionCosts.Hide();
        }

        private void PresentExpansionCosts(bool pockets)
        {
            if (expansionCosts == null)
                return;
            ItemCatalog catalog = ItemCatalog.Current;
            var rows = new List<ItemListView.Entry>();
            void Add(CargoKind kind, int quantity, int price, string action)
            {
                string cost = CargoStack.MaterialName(kind) + $" ×{quantity}";
                if (price > 0)
                    cost += GameText.Get("training.zennCost", " + {0} Zenn", price);
                rows.Add(new ItemListView.Entry(cost, action, catalog.Icon(kind)));
            }
            if (pockets)
            {
                if (!progress.trapPocketUnlocked) Add(CargoKind.Parts, CampaignRules.TrapPocketParts, CampaignRules.PocketCredits,
                    GameText.Get("training.unlockTrap", "Unlock trap pocket"));
                if (!progress.supplyPocketUnlocked) Add(CargoKind.Cloth, CampaignRules.SupplyPocketCloth, CampaignRules.PocketCredits,
                    GameText.Get("training.unlockSupply", "Unlock supply pocket"));
            }
            else
            {
                if (progress.packCapacity < 12) Add(CargoKind.Cloth, CampaignRules.PackCost(progress.packCapacity), 0,
                    GameText.Get("training.packShort", "Expand backpack"));
                if (!progress.retainUnlocked) Add(CargoKind.Cloth, CampaignRules.RetainCloth, CampaignRules.RetainCredits,
                    GameText.Get("training.unlockRetained", "Unlock retained slot"));
            }
            expansionCosts.Show(GameText.Get("training.costs", "Slot requirements"), rows, -1, null, false);
        }
    }
}
