using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Prototype
{
    [CreateAssetMenu(menuName = "Dandelion/Attack Pattern")]
    public sealed class AttackPattern : ScriptableObject
    {
        [SerializeField] private List<Vector2Int> cardinal = new() { Vector2Int.up };
        [SerializeField] private List<Vector2Int> diagonal = new() { Vector2Int.one };

        public IEnumerable<Vector2Int> Offsets(Vector2Int direction)
        {
            bool isDiagonal = direction.x != 0 && direction.y != 0;
            Vector2Int reference = isDiagonal ? Vector2Int.one : Vector2Int.up;
            int cosine = (reference.x * direction.x + reference.y * direction.y) / reference.sqrMagnitude;
            int sine = (reference.x * direction.y - reference.y * direction.x) / reference.sqrMagnitude;
            foreach (Vector2Int offset in isDiagonal ? diagonal : cardinal)
                yield return new Vector2Int(offset.x * cosine - offset.y * sine, offset.x * sine + offset.y * cosine);
        }

        public bool Contains(bool isDiagonal, Vector2Int offset) => (isDiagonal ? diagonal : cardinal).Contains(offset);

        public void Toggle(bool isDiagonal, Vector2Int offset)
        {
            if (offset == Vector2Int.zero)
                return;

            List<Vector2Int> offsets = isDiagonal ? diagonal : cardinal;
            if (!offsets.Remove(offset))
                offsets.Add(offset);
        }
    }
}
