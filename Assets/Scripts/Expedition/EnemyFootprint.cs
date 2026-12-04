using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    public static class EnemyFootprint
    {
        public static bool Occupies(EnemyProgress enemy, Vector2Int cell) => Occupies(enemy, enemy.position, cell);

        public static bool Occupies(EnemyProgress enemy, Vector2Int anchor, Vector2Int cell)
        {
            int size = Size(enemy);
            Vector2Int relative = cell - anchor;
            return relative.x >= 0 && relative.y >= 0 && relative.x < size && relative.y < size;
        }

        public static IEnumerable<Vector2Int> EnteredCells(EnemyProgress enemy, Vector2Int previousAnchor)
        {
            int size = Size(enemy);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var cell = enemy.position + new Vector2Int(x, y);
                    if (!Occupies(enemy, previousAnchor, cell))
                        yield return cell;
                }
            }
        }

        public static bool Fits(EnemyProgress enemy, Vector2Int destination, Func<Vector2Int, bool> blocks)
        {
            int size = Size(enemy);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (blocks(destination + new Vector2Int(x, y)))
                        return false;
                }
            }
            return true;
        }

        public static bool Hit(EnemyProgress enemy, IEnumerable<Vector2Int> targets)
        {
            foreach (Vector2Int target in targets)
            {
                if (Occupies(enemy, target))
                    return true;
            }
            return false;
        }

        public static Vector2Int ClosestCell(EnemyProgress enemy, Vector2Int target)
        {
            int edge = Size(enemy) - 1;
            return new Vector2Int(Mathf.Clamp(target.x, enemy.position.x, enemy.position.x + edge),
                Mathf.Clamp(target.y, enemy.position.y, enemy.position.y + edge));
        }

        private static int Size(EnemyProgress enemy) => enemy.kind == EnemyKind.TestRobot ? 2 : 1;

        public static bool CanBePushed(EnemyProgress enemy, bool heavy) => heavy ||
            (enemy.kind != EnemyKind.TestRobot && (!ExpeditionTurns.IsBoss(enemy.kind) ||
                (enemy.kind == EnemyKind.GiantShawarma && enemy.recovering)));

        public static bool TryPush(EnemyProgress enemy, Vector2Int direction, bool heavy, Func<Vector2Int, bool> blocks)
        {
            if (!CanBePushed(enemy, heavy))
                return false;
            if (direction == Vector2Int.zero)
                return false;
            Vector2Int destination = enemy.position + direction;
            if (!Fits(enemy, destination, blocks))
                return false;
            enemy.position = destination;
            enemy.warning.Clear();
            return true;
        }
    }
}
