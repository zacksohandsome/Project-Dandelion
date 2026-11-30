using System;
using System.Collections.Generic;
using Dandelion.Expedition;
using UnityEngine;

namespace Dandelion.Campaign
{
    [Serializable]
    public sealed class CampaignProgress
    {
        public int version = 1;
        public string profileId;
        public int revision;
        public bool orientationPassed;
        public int briefedServices;
        public int credits = 60;
        public int experience;
        public int cloth;
        public int parts = 4;
        public int specimens = 1;
        public int straps;
        public int heatCloth;
        public int springs;
        public int attackRank;
        public int healthRank;
        public int packCapacity = 6;
        public bool retainUnlocked;
        public bool trapPocketUnlocked;
        public bool supplyPocketUnlocked;
        public bool bossUnlocked;
        public bool evacuatedWithBossTool;
        public int clearedDistricts;
        public int clearCount;
        public int craftRandom;
        public List<Gear> warehouse = new();
        public string weaponId;
        public string armorId;
        public string charmId;
        public string spareId;
        public string activeCheckpoint;
        public List<string> dispatchedGear = new();
        public string settledDispatch;
        public string settlementSummary;

        public bool HasDispatch => !string.IsNullOrEmpty(activeCheckpoint);

        public bool HasCleared(CargoDistrict district) => (clearedDistricts & (1 << (int)district)) != 0;

        public ExpeditionState ActiveRun() => HasDispatch ? JsonUtility.FromJson<ExpeditionState>(activeCheckpoint) : null;

        public static CampaignProgress New(int seed)
        {
            var progress = new CampaignProgress { profileId = Guid.NewGuid().ToString("N"), craftRandom = seed == 0 ? 1 : seed };
            Gear starter = progress.CreateGear(GearKind.BasicTool);
            progress.warehouse.Add(starter);
            progress.weaponId = starter.id;
            return progress;
        }

        public Gear CreateGear(GearKind kind, GearRarity rarity = GearRarity.Common) =>
            new() { id = Guid.NewGuid().ToString("N"), kind = kind, rarity = rarity };

        public Gear FindGear(string id) => string.IsNullOrEmpty(id) ? null : warehouse.Find(item => item.id == id);

        public ExpeditionLoadout PrepareLoadout()
        {
            Gear Copy(string id)
            {
                Gear item = FindGear(id);
                return item == null ? null : JsonUtility.FromJson<Gear>(JsonUtility.ToJson(item));
            }

            var loadout = new ExpeditionLoadout
            {
                weapon = Copy(weaponId),
                armor = Copy(armorId),
                charm = Copy(charmId),
                capacity = packCapacity,
                retainUnlocked = retainUnlocked,
                trapPocketUnlocked = trapPocketUnlocked,
                supplyPocketUnlocked = supplyPocketUnlocked,
                attackRank = attackRank,
                healthRank = healthRank
            };
            Gear spare = Copy(spareId);
            if (spare != null)
                loadout.AddGear(spare);
            return loadout;
        }

        public bool IsValid()
        {
            if (version != 1 || string.IsNullOrEmpty(profileId) || credits < 0 || experience < 0 || cloth < 0 || parts < 0 ||
                specimens < 0 || straps < 0 || heatCloth < 0 || springs < 0 ||
                clearCount < 0 || briefedServices is < 0 or > 63 || (clearedDistricts & ~((2 << CargoDistricts.Count) - 2)) != 0 ||
                revision < 0 || craftRandom == 0 || warehouse == null || dispatchedGear == null)
                return false;
            var ids = new HashSet<string>();
            foreach (Gear item in warehouse)
            {
                if (item == null || !item.IsValid() || !ids.Add(item.id))
                    return false;
            }
            if (!ValidSelection(weaponId, GearSlot.Weapon) || !ValidSelection(armorId, GearSlot.Armor) ||
                !ValidSelection(charmId, GearSlot.Charm) || (!string.IsNullOrEmpty(spareId) && !ids.Contains(spareId)) ||
                !PrepareLoadout().IsValid())
                return false;
            if (!HasDispatch)
                return dispatchedGear.Count == 0;
            ExpeditionState active = ActiveRun();
            if (active == null || !active.IsValid() || active.result != ExpeditionResult.Exploring || active.loadout == null)
                return false;
            return dispatchedGear.TrueForAll(ids.Contains) && new HashSet<string>(dispatchedGear).Count == dispatchedGear.Count;
        }

        private bool ValidSelection(string id, GearSlot slot) => string.IsNullOrEmpty(id) || FindGear(id)?.Slot == slot;
    }
}
