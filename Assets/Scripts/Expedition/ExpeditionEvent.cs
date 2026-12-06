using System;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    internal enum ExpeditionTravel { None, Step, Charge, Contact, Recoil, Shove, Crate }
    internal enum ExpeditionAttackVisual { None, Thrust, Sweep, Shove, DualThrust }

    public enum ExpeditionItemType { None, Material, Gear, Formula }

    [Serializable]
    public struct ExpeditionItemChange
    {
        public ExpeditionItemType type;
        public int itemId;
        public int amount;

        public ExpeditionItemChange(CargoKind kind, int amount) : this(ExpeditionItemType.Material, (int)kind, amount) { }
        public ExpeditionItemChange(GearKind kind) : this(ExpeditionItemType.Gear, (int)kind, 1) { }
        public ExpeditionItemChange(ResearchFormula formula, int amount) : this(ExpeditionItemType.Formula, (int)formula, amount) { }

        private ExpeditionItemChange(ExpeditionItemType type, int itemId, int amount)
        {
            this.type = type;
            this.itemId = itemId;
            this.amount = amount;
        }

        public bool HasItem => type != ExpeditionItemType.None;
        public string Name => type switch
        {
            ExpeditionItemType.Material => CargoStack.MaterialName((CargoKind)itemId),
            ExpeditionItemType.Gear => new Gear { kind = (GearKind)itemId }.Name,
            ExpeditionItemType.Formula => ResearchSamples.Name((ResearchFormula)itemId),
            _ => ""
        };

        public string Description => amount > 0 ? GameText.Get("event.itemTaken", "Picked up {0} ×{1}", Name, amount) :
            GameText.Get("event.itemUsed", "Used {0} ×{1}", Name, -(long)amount);

        public Sprite Icon(ItemCatalog catalog) => type switch
        {
            ExpeditionItemType.Material => catalog.Icon((CargoKind)itemId),
            ExpeditionItemType.Gear => catalog.Icon((GearKind)itemId),
            ExpeditionItemType.Formula => catalog.Icon((ResearchFormula)itemId),
            _ => null
        };

        public bool IsValid() => type switch
        {
            ExpeditionItemType.None => amount == 0,
            ExpeditionItemType.Material => amount != 0 && itemId != (int)CargoKind.Gear && ItemCatalog.IsCargo((CargoKind)itemId),
            ExpeditionItemType.Gear => amount == 1 && ItemCatalog.IsGear((GearKind)itemId),
            ExpeditionItemType.Formula => (amount is 1 or -1) && Enum.IsDefined(typeof(ResearchFormula), itemId),
            _ => false
        };
    }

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
        public ActorMotion motion;
        public int actorIndex = -1;
        public Vector2Int direction;
        public ExpeditionItemChange item;
        public JournalPhrase phrase;

        [NonSerialized] internal ExpeditionTravel travel;
        [NonSerialized] internal FloorProgress arrival;
        [NonSerialized] internal Vector2Int[] warning;
        [NonSerialized] internal int? playerHealth;
        [NonSerialized] internal bool defeated;
        [NonSerialized] internal ExpeditionAttackVisual attackVisual;
        [NonSerialized] internal GearKind? attackGear;
        [NonSerialized] internal bool endsAttack;
        [NonSerialized] internal bool returnStampCue;
        [NonSerialized] internal bool enemyStrike;
        [NonSerialized] internal Vector2Int enemyAttackOrigin;
        [NonSerialized] internal Vector2Int[] enemySpecialArea;
        [NonSerialized] internal Vector2Int[] enemyTerrainIce;
        [NonSerialized] internal Vector2Int[] enemyTerrainConveyor;
        [NonSerialized] internal bool enemyTerrainReversed;
        [NonSerialized] internal CargoKind? enemyBait;

        public string DisplayLabel => phrase.Present(label);
        public string Description => phrase.kind == JournalPhraseKind.HealthRecovered
            ? GameText.Get("journal.consumableResult", "{0} · {1}", item.Description, DisplayLabel)
            : item.HasItem ? item.Description : damage > 0
            ? GameText.Get("field.eventDamage", "{0} −{1} HP · ×{2:0.##}", DisplayLabel, damage, multiplier) : DisplayLabel;
    }
}
