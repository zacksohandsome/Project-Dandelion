using UnityEngine;

namespace Dandelion.Expedition
{
    public static class ExpeditionDamage
    {
        public static int Resolve(int damage, int defense = 0, float mitigation = 0f, float multiplier = 1f)
        {
            float reduced = (damage * multiplier - defense) * (1f - mitigation);
            return Mathf.Max(1, Mathf.FloorToInt(reduced + 0.5f));
        }
    }
}
