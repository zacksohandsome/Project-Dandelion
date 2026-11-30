using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    public static class EnemyFootprint
    {
        public static bool Occupies(EnemyProgress enemy, Vector2Int cell)
        {
            int size = enemy.kind == EnemyKind.TestRobot ? 2 : 1;
            Vector2Int relative = cell - enemy.position;
            return relative.x >= 0 && relative.y >= 0 && relative.x < size && relative.y < size;
        }

        public static bool Fits(EnemyProgress enemy, Vector2Int destination, Func<Vector2Int, bool> blocks)
        {
            int size = enemy.kind == EnemyKind.TestRobot ? 2 : 1;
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

        public static bool TryPush(EnemyProgress enemy, Vector2Int direction, bool heavy, Func<Vector2Int, bool> blocks)
        {
            if (!heavy && (enemy.kind == EnemyKind.TestRobot || (enemy.kind == EnemyKind.GiantShawarma && !enemy.recovering)))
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
