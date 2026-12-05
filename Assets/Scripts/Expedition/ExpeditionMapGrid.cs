using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Dandelion.Expedition
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ExpeditionMapGrid : MaskableGraphic
    {
        private struct Mark
        {
            public readonly Vector2Int Cell;
            public readonly Vector2 Min;
            public readonly Vector2 Max;
            public readonly Color32 Color;
            public readonly bool Diamond;

            public Mark(Vector2Int cell, Vector2 min, Vector2 max, Color32 color, bool diamond)
            {
                Cell = cell;
                Min = min;
                Max = max;
                Color = color;
                Diamond = diamond;
            }
        }

        private readonly List<Mark> marks = new();
        private Vector2Int dimensions;

        protected ExpeditionMapGrid() => useLegacyMeshGeneration = false;

        internal void SetGridSize(Vector2Int size)
        {
            dimensions = size;
            raycastTarget = false;
        }

        internal void Add(Vector2Int cell, Vector2 lower, Vector2 upper, Color tint, bool diamond = false) =>
            marks.Add(new Mark(cell, lower, upper, tint, diamond));

        // 以同一個 UI mesh 繪製地坪與標記，切換地圖時免為每格建立 GameObject。
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (dimensions.x <= 0 || dimensions.y <= 0)
                return;
            Rect area = rectTransform.rect;
            var size = new Vector2(area.width / dimensions.x, area.height / dimensions.y);
            Vector2 tile = Vector2.Max(Vector2.zero, size - 2f * Vector2.one);
            foreach (Mark mark in marks)
            {
                Vector2 origin = area.min + Vector2.Scale(mark.Cell, size) + Vector2.one;
                Vector2 low = origin + Vector2.Scale(mark.Min, tile);
                Vector2 high = origin + Vector2.Scale(mark.Max, tile);
                AddQuad(mesh, low, high, mark.Color, mark.Diamond);
            }
        }

        private static void AddQuad(VertexHelper mesh, Vector2 low, Vector2 high, Color32 tint, bool diamond)
        {
            int index = mesh.currentVertCount;
            Vector2 center = (low + high) * .5f;
            mesh.AddVert(diamond ? new Vector2(center.x, low.y) : low, tint, Vector2.zero);
            mesh.AddVert(diamond ? new Vector2(low.x, center.y) : new Vector2(low.x, high.y), tint, Vector2.zero);
            mesh.AddVert(diamond ? new Vector2(center.x, high.y) : high, tint, Vector2.zero);
            mesh.AddVert(diamond ? new Vector2(high.x, center.y) : new Vector2(high.x, low.y), tint, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index + 2, index + 3, index);
        }
    }
}
