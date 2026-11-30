using System;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    [Serializable]
    public sealed class ExpeditionEvent
    {
        public int turn;
        public int floor;
        public RoomCue cue;
        public Vector2Int cell;
        public string label;
        public int damage;
        public float multiplier = 1f;
        public bool silent;

        public string Description => damage > 0 ? $"{label} −{damage} HP · ×{multiplier:0.##}" : label;
    }
}
