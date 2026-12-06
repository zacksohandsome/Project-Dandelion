using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Dandelion.Expedition
{
    internal sealed class ExpeditionAimOverlay : IDisposable
    {
        private const float Edge = .045f;
        private const float Corner = .23f;
        private static readonly Color Fill = new(.48f, .91f, 1f, .27f);
        private static readonly Color Line = new(.37f, .96f, 1f, .96f);
        private static readonly Vector2Int[] Neighbors =
            { Vector2Int.left, Vector2Int.right, Vector2Int.down, Vector2Int.up };
        private readonly GameObject surface;
        private readonly Grid grid;
        private readonly Mesh mesh;
        private readonly List<Vector3> positions = new();
        private readonly List<Color> colors = new();
        private readonly List<int> triangles = new();
        private readonly List<Vector2> uv = new();

        internal ExpeditionAimOverlay(Tilemap aim, Grid grid)
        {
            this.grid = grid;
            TilemapRenderer source = aim.GetComponent<TilemapRenderer>();
            surface = new GameObject("Aim geometry", typeof(MeshFilter), typeof(MeshRenderer));
            surface.transform.SetParent(aim.transform, false);
            MeshRenderer renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = source.sharedMaterial;
            renderer.sortingLayerID = source.sortingLayerID;
            renderer.sortingOrder = source.sortingOrder + 1;
            mesh = new Mesh { name = "Selected expedition cells" };
            mesh.MarkDynamic();
            surface.GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        internal void Draw(IEnumerable<Vector2Int> selectable, Vector2Int? selected, IEnumerable<Vector2Int> affected,
            Func<Vector2Int, bool> warned)
        {
            positions.Clear();
            colors.Clear();
            triangles.Clear();
            uv.Clear();
            foreach (Vector2Int cell in selectable)
            {
                if (warned(cell))
                {
                    Quad(cell, .02f, .3f, .065f, .7f, Line);
                    Quad(cell, .935f, .3f, .98f, .7f, Line);
                    Quad(cell, .3f, .02f, .7f, .065f, Line);
                    Quad(cell, .3f, .935f, .7f, .98f, Line);
                }
                else
                    Quad(cell, .035f, .035f, .965f, .965f, Fill);
            }

            var area = new HashSet<Vector2Int>(affected);
            foreach (Vector2Int cell in area)
            {
                if (!area.Contains(cell + Neighbors[0])) Quad(cell, 0, 0, Edge, 1, Line);
                if (!area.Contains(cell + Neighbors[1])) Quad(cell, 1 - Edge, 0, 1, 1, Line);
                if (!area.Contains(cell + Neighbors[2])) Quad(cell, 0, 0, 1, Edge, Line);
                if (!area.Contains(cell + Neighbors[3])) Quad(cell, 0, 1 - Edge, 1, 1, Line);
            }

            if (selected.HasValue)
                DrawCorners(selected.Value);
            Upload();
        }

        internal void DrawConveyors(IEnumerable<Vector2Int> cells, bool reversed, HashSet<Vector2Int> reversedSoFar = null)
        {
            positions.Clear();
            colors.Clear();
            triangles.Clear();
            uv.Clear();
            var stripe = new Color(.93f, .69f, .29f, .74f);
            foreach (Vector2Int cell in cells)
            {
                Quad(cell, .07f, .19f, .93f, .24f, stripe);
                Quad(cell, .07f, .76f, .93f, .81f, stripe);
                Quad(cell, .26f, .46f, .74f, .54f, stripe);
                bool facesLeft = reversedSoFar == null || reversedSoFar.Contains(cell) ? reversed : !reversed;
                float end = facesLeft ? .26f : .74f;
                float sign = facesLeft ? 1f : -1f;
                for (int part = 0; part < 3; part++)
                {
                    float x = end + sign * part * .075f;
                    float span = (part + 1) * .055f;
                    Quad(cell, x - .04f, .48f - span, x + .04f, .52f + span, stripe);
                }
            }
            Upload();
        }

        private void Upload()
        {
            mesh.Clear();
            mesh.SetVertices(positions);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0, true);
            surface.SetActive(positions.Count > 0);
        }

        internal void Hide() => surface.SetActive(false);

        private void DrawCorners(Vector2Int cell)
        {
            const float inset = .11f;
            const float width = .055f;
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                {
                    float minX = x == 0 ? inset : 1 - inset - Corner;
                    float minY = y == 0 ? inset : 1 - inset - Corner;
                    float horizontal = y == 0 ? minY : minY + Corner - width;
                    float vertical = x == 0 ? minX : minX + Corner - width;
                    Quad(cell, minX, horizontal, minX + Corner, horizontal + width, Color.white);
                    Quad(cell, vertical, minY, vertical + width, minY + Corner, Color.white);
                }
        }

        private void Quad(Vector2Int cell, float left, float bottom, float right, float top, Color color)
        {
            int vertex = positions.Count;
            positions.Add(Point(cell, left, bottom));
            positions.Add(Point(cell, left, top));
            positions.Add(Point(cell, right, top));
            positions.Add(Point(cell, right, bottom));
            for (int index = 0; index < 4; index++)
            {
                colors.Add(color);
                uv.Add(new Vector2(.5f, .5f));
            }
            triangles.Add(vertex);
            triangles.Add(vertex + 1);
            triangles.Add(vertex + 2);
            triangles.Add(vertex);
            triangles.Add(vertex + 2);
            triangles.Add(vertex + 3);
        }

        private Vector3 Point(Vector2Int cell, float x, float y) =>
            surface.transform.InverseTransformPoint(grid.CellToWorld(new Vector3Int(cell.x, cell.y, 0)) +
                grid.transform.TransformVector(new Vector3(x * grid.cellSize.x, y * grid.cellSize.y, 0)));

        public void Dispose()
        {
            UnityEngine.Object.Destroy(mesh);
        }
    }
}
