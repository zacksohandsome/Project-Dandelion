using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    public sealed class ExpeditionMap : MonoBehaviour
    {
        private static readonly Color PanelColor = new(.056f, .084f, .096f, .98f);
        private static readonly Color UnknownColor = new(.082f, .108f, .127f);
        private static readonly Color OutlineColor = new(.16f, .24f, .29f);
        private static readonly Color PassageColor = new(.38f, .54f, .57f);
        private static readonly Color RefugeColor = new(.19f, .58f, .55f);
        private static readonly Color MarkerColor = new(.98f, .77f, .38f);
        private static readonly Color ExitColor = new(.43f, .84f, .53f);

        public static ExpeditionMap Show(Transform parent, Font font, ExpeditionBoard board, ExpeditionState state, FloorProgress progress)
        {
            RectTransform panel = Region("Floor map", parent, new Vector2(.14f, .13f), new Vector2(.86f, .87f));
            Paint(panel, PanelColor);
            var map = panel.gameObject.AddComponent<ExpeditionMap>();
            Label(panel, font, $"{CargoDistricts.Name(state.district)}  /  Floor {state.floor + 1}", 28,
                new Vector2(.06f, .81f), new Vector2(.94f, .96f));
            RectTransform grid = Region("Discovered floor and corridors", panel, new Vector2(.06f, .15f), new Vector2(.67f, .80f));
            BoundsInt bounds = board.GroundBounds;
            for (int y = bounds.yMin; y < bounds.yMax; y++)
            {
                for (int x = bounds.xMin; x < bounds.xMax; x++)
                {
                    float left = (x - bounds.xMin) / (float)bounds.size.x;
                    float bottom = (y - bounds.yMin) / (float)bounds.size.y;
                    Vector2 step = new(1f / bounds.size.x, 1f / bounds.size.y);
                    Vector2 start = new(left, bottom);
                    Vector2Int cell = new(x, y);
                    RectTransform tile = Region($"Cell {x},{y}", grid, start, start + step);
                    tile.offsetMin = Vector2.one;
                    tile.offsetMax = -Vector2.one;
                    Paint(tile, CellColor(board, state, progress, cell));
                }
            }
            Label(panel, font, Legend(board, progress), 17, new Vector2(.71f, .14f), new Vector2(.95f, .80f), TextAnchor.UpperLeft);
            Label(panel, font, "M / Esc  Close map", 17, new Vector2(.06f, .04f), new Vector2(.94f, .13f));
            return map;
        }

        private static Color CellColor(ExpeditionBoard board, ExpeditionState state, FloorProgress progress, Vector2Int cell)
        {
            int room = board.DiscoveryMask(cell);
            if (room == 0 || !board.IsDiscovered(progress, cell))
                return UnknownColor;
            if (cell == state.player)
                return MarkerColor;
            if (cell == board.Exit)
                return ExitColor;
            if (board.Blocks(cell))
                return OutlineColor;
            if (board.InRefuge(cell))
                return RefugeColor;
            return PassageColor;
        }

        private static string Legend(ExpeditionBoard board, FloorProgress progress)
        {
            var text = new StringBuilder("<color=#fac462>■</color> You\n<color=#6ed688>■</color> Lift / exit\n<color=#30948c>■</color> Safe station\n");
            int known = progress.sightedRooms | progress.discoveredRooms;
            for (int room = 0; room < board.RoomCount; room++)
            {
                int bit = 1 << room;
                if ((known & bit) == 0)
                    continue;
                text.AppendLine();
                text.Append(board.SignName(room));
                if ((progress.discoveredRooms & bit) == 0)
                    text.Append("  ·  sign only");
            }
            return text.ToString();
        }

        private static RectTransform Region(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var region = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)region.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static void Paint(RectTransform region, Color color)
        {
            Image image = region.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private static void Label(RectTransform panel, Font font, string content, int size, Vector2 min, Vector2 max,
            TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            Text label = Region("Map text", panel, min, max).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = new Color(.84f, .91f, .93f);
            label.alignment = alignment;
            label.supportRichText = true;
            label.raycastTarget = false;
            label.text = content;
        }
    }
}
