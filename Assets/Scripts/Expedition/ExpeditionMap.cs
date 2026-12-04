using System.Collections.Generic;
using System.Text;
using Dandelion.Prototype;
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
        private static readonly Color EvacuationColor = new(.55f, .78f, 1f);
        private static readonly Color EnemyColor = new Color32(255, 115, 121, 255);
        private static readonly Color LootColor = new Color32(124, 219, 255, 255);
        private static readonly Color TrapColor = new Color32(205, 160, 255, 255);
        private static readonly Color MechanismColor = new Color32(255, 178, 92, 255);

        public static ExpeditionMap Show(Transform parent, Font font, ExpeditionTurns turns)
        {
            ExpeditionBoard board = turns.Board;
            ExpeditionState state = turns.State;
            FloorProgress progress = turns.Current;
            var loot = new HashSet<Vector2Int>(turns.GroundLootCells());
            var traps = new HashSet<Vector2Int>(progress.Traps);
            var echoed = new HashSet<Vector2Int>();
            if (turns.EchoActive)
                foreach (EnemyProgress enemy in progress.enemies)
                    if (enemy.health > 0 && GridGeometry.Distance(state.player, enemy.position) <= 9)
                        echoed.Add(enemy.position);
            RectTransform panel = Region("Floor map", parent, new Vector2(.14f, .13f), new Vector2(.86f, .87f));
            Paint(panel, PanelColor);
            var map = panel.gameObject.AddComponent<ExpeditionMap>();
            Label(panel, font, GameText.Get("map.floor", "{0}  /  Floor {1}", CargoDistricts.Name(state.district), state.floor + 1), 28,
                new Vector2(.06f, .81f), new Vector2(.94f, .96f));
            BoundsInt bounds = board.GroundBounds;
            RectTransform mapArea = Region("Map area", panel, new Vector2(.06f, .15f), new Vector2(.67f, .80f));
            RectTransform grid = Region("Discovered floor and corridors", mapArea, Vector2.zero, Vector2.one);
            var fit = grid.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio = bounds.size.x / (float)bounds.size.y;
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            Vector2 step = new(1f / bounds.size.x, 1f / bounds.size.y);
            int markedRoom = progress.exitRoomRevealed ? board.DiscoveryMask(board.Exit) : 0;
            for (int y = bounds.yMin; y < bounds.yMax; y++)
            {
                for (int x = bounds.xMin; x < bounds.xMax; x++)
                {
                    float left = (x - bounds.xMin) / (float)bounds.size.x;
                    float bottom = (y - bounds.yMin) / (float)bounds.size.y;
                    Vector2 start = new(left, bottom);
                    Vector2Int cell = new(x, y);
                    RectTransform tile = Region($"Cell {x},{y}", grid, start, start + step);
                    tile.offsetMin = Vector2.one;
                    tile.offsetMax = -Vector2.one;
                    bool known = board.HasGround(cell) && board.IsDiscovered(progress, cell);
                    Paint(tile, CellColor(board, cell, known));
                    if (!known && markedRoom != 0 && board.DiscoveryMask(cell) == markedRoom)
                        Paint(tile, Color.Lerp(UnknownColor, ExitColor, .22f));
                    if (!known && echoed.Contains(cell))
                        PaintEnemyOutline(tile);
                    if (!known || board.Blocks(cell))
                        continue;

                    if (turns.VisibleEnemyAt(cell) != null)
                        PaintEnemyOutline(tile);
                    if (loot.Contains(cell))
                        Paint(Region("Loot", tile, new Vector2(.58f, .58f), new Vector2(.86f, .86f)), LootColor);
                    if (traps.Contains(cell))
                    {
                        RectTransform trap = Region("Trap", tile, new Vector2(.60f, .16f), new Vector2(.83f, .39f));
                        trap.localRotation = Quaternion.Euler(0f, 0f, 45f);
                        Paint(trap, TrapColor);
                    }
                    if (board.HeavySwitch == cell || (progress.mechanisms != null && board.CrateSwitch == cell))
                        Paint(Region("Mechanism", tile, new Vector2(.14f, .58f), new Vector2(.42f, .86f)), MechanismColor);
                    if (progress.mechanisms != null && board.DropPlate == cell)
                    {
                        Paint(Region("Side press left jaw", tile, new Vector2(.14f, .58f), new Vector2(.23f, .86f)), MechanismColor);
                        Paint(Region("Side press right jaw", tile, new Vector2(.33f, .58f), new Vector2(.42f, .86f)), MechanismColor);
                    }
                    if (cell == state.player || cell == board.Exit)
                        Paint(Region(cell == state.player ? "Player" : "Exit", tile, new Vector2(.30f, .30f), new Vector2(.70f, .70f)),
                            cell == state.player ? MarkerColor : state.OnFinalFloor ? EvacuationColor : ExitColor);
                }
            }
            Label(panel, font, Legend(board, progress, state.OnFinalFloor), 17, new Vector2(.71f, .14f), new Vector2(.95f, .80f), TextAnchor.UpperLeft);
            Label(panel, font, GameText.Ui("M / Esc  Close map"), 17, new Vector2(.06f, .04f), new Vector2(.94f, .13f));
            return map;
        }

        private static Color CellColor(ExpeditionBoard board, Vector2Int cell, bool known)
        {
            if (!known)
                return UnknownColor;
            if (board.Blocks(cell))
                return OutlineColor;
            Color ground = board.InRefuge(cell) ? RefugeColor : PassageColor;
            return board.Hazard == cell ? Color.Lerp(ground, MechanismColor, .62f) : ground;
        }

        private static void PaintEnemyOutline(RectTransform tile)
        {
            Paint(Region("Enemy left", tile, new Vector2(0f, 0f), new Vector2(.12f, 1f)), EnemyColor);
            Paint(Region("Enemy right", tile, new Vector2(.88f, 0f), new Vector2(1f, 1f)), EnemyColor);
            Paint(Region("Enemy top", tile, new Vector2(.12f, .88f), new Vector2(.88f, 1f)), EnemyColor);
            Paint(Region("Enemy bottom", tile, new Vector2(.12f, 0f), new Vector2(.88f, .12f)), EnemyColor);
        }

        private static string Legend(ExpeditionBoard board, FloorProgress progress, bool finalFloor)
        {
            string destination = finalFloor ? GameText.Get("map.evacuation", "<color=#8cc7ff>■</color> Evacuation") :
                GameText.Get("map.lift", "<color=#6ed688>■</color> Freight lift");
            var text = new StringBuilder(GameText.Get("map.terrainLegend", "<color=#fac462>■</color> You\n" +
                "{0}\n<color=#30948c>■</color> Safe area\n" +
                "<color=#ff7379>□</color> Enemy\n<color=#7cdbff>■</color> Ground loot\n" +
                "<color=#cda0ff>◆</color> Placed trap\n<color=#ffb25c>■</color> Hazard / mechanism\n", destination));
            if (progress.mechanisms != null)
                text.AppendLine(GameText.Get("map.sidePress", "<color=#ffb25c>Ⅱ</color> Side press"));
            int known = progress.sightedRooms | progress.discoveredRooms;
            if (progress.exitRoomRevealed)
                text.AppendLine(GameText.Get("map.exitRoomMarked", "Exit room marked"));
            for (int room = 0; room < board.RoomCount; room++)
            {
                int bit = 1 << room;
                if ((known & bit) == 0)
                    continue;
                text.AppendLine();
                text.Append(board.SignName(room));
                if ((progress.discoveredRooms & bit) == 0)
                    text.Append("  ·  ").Append(GameText.Ui("sign only"));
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
