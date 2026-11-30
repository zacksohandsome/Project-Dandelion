using System;
using UnityEngine;

namespace Dandelion.Prototype
{
    public static class GridGeometry
    {
        public static bool CanStep(Vector2Int from, Vector2Int to, Func<Vector2Int, bool> blocks)
        {
            Vector2Int delta = to - from;
            return !blocks(to) && (delta.x == 0 || delta.y == 0 ||
                !blocks(from + new Vector2Int(delta.x, 0)) || !blocks(from + new Vector2Int(0, delta.y)));
        }

        public static bool ClearLine(Vector2Int from, Vector2Int to, Func<Vector2Int, bool> blocks)
        {
            Vector2Int delta = to - from;
            int steps = Distance(from, to);
            Vector2Int previous = from;
            for (int step = 1; step <= steps; step++)
            {
                Vector2Int next = from + Vector2Int.RoundToInt((Vector2)delta * step / steps);
                if (!CanStep(previous, next, blocks))
                    return false;
                previous = next;
            }
            return true;
        }

        public static int Distance(Vector2Int from, Vector2Int to) => Mathf.Max(Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y));

        public static Vector2Int Direction(Vector2Int delta) => new(Math.Sign(delta.x), Math.Sign(delta.y));
    }
}
