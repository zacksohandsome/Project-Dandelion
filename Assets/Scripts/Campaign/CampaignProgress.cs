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
        public int defenseRank;
        [SerializeReference] public CampaignCollection collection;
        public int packCapacity = ExpeditionLoadout.InitialCapacity;
        public bool retainUnlocked;
        public bool trapPocketUnlocked;
        public bool supplyPocketUnlocked;
        public bool bossUnlocked;
        public bool evacuatedWithBossTool;
        public int clearedDistricts;
        public int clearCount;
        public int craftRandom;
        public List<Gear> warehouse = new();
        public List<CargoStack> storedSupplies = new();
        public List<CargoStack> storedMaterials = new();
        public List<CargoStack> packedSupplies = new();
        [SerializeReference] public CargoStack nextTrapPocket;
        [SerializeReference] public CargoStack nextSupplyPocket;
        [SerializeReference] public CargoStack nextRetainedSupply;
        public string weaponId;
        public string armorId;
        public string charmId;
        public string spareId;
        public string nextRetainedGearId;
        public List<string> packedGear = new();
        public string activeCheckpoint;
        public List<string> dispatchedGear = new();
        public string settledDispatch;
        public string settlementSummary;
        [SerializeReference] public ExpeditionSettlement settlement;

        public bool HasDispatch => !string.IsNullOrEmpty(activeCheckpoint);
        public List<CargoStack> StoredSupplies => storedSupplies ??= new List<CargoStack>();
        private List<CargoStack> AdditionalMaterials => storedMaterials ??= new List<CargoStack>();
        public List<CargoStack> PackedSupplies => packedSupplies ??= new List<CargoStack>();
        public List<string> PackedGear => packedGear ??= new List<string>();
        public int DraftPackUsed => PackedSupplies.Count + PackedGear.Count + (string.IsNullOrEmpty(spareId) ? 0 : 1);

        public static bool IsMaterial(CargoKind kind) =>
            kind != CargoKind.Gear && Enum.IsDefined(typeof(CargoKind), kind) && !CampaignSupplyStorage.IsSupply(kind);

        private static bool IsAdditionalMaterial(CargoKind kind) => IsMaterial(kind) &&
            kind is not (CargoKind.Cloth or CargoKind.Parts or CargoKind.Specimen or CargoKind.Strap or CargoKind.HeatCloth or CargoKind.Spring);

        public int MaterialQuantity(CargoKind kind) => kind switch
        {
            CargoKind.Cloth => cloth,
            CargoKind.Parts => parts,
            CargoKind.Specimen => specimens,
            CargoKind.Strap => straps,
            CargoKind.HeatCloth => heatCloth,
            CargoKind.Spring => springs,
            _ => CampaignSupplyStorage.Count(CampaignSupplyStorage.IsSupply(kind) ? StoredSupplies : AdditionalMaterials, kind)
        };

        internal void ChangeMaterialQuantity(CargoKind kind, int change)
        {
            switch (kind)
            {
                case CargoKind.Cloth: cloth += change; break;
                case CargoKind.Parts: parts += change; break;
                case CargoKind.Specimen: specimens += change; break;
                case CargoKind.Strap: straps += change; break;
                case CargoKind.HeatCloth: heatCloth += change; break;
                case CargoKind.Spring: springs += change; break;
                default:
                    List<CargoStack> stacks = CampaignSupplyStorage.IsSupply(kind) ? StoredSupplies : AdditionalMaterials;
                    if (change > 0)
                        CampaignSupplyStorage.Add(stacks, kind, change, CargoStack.MaximumStoredQuantity);
                    else if (change < 0)
                        CampaignSupplyStorage.Remove(stacks, kind, -change);
                    break;
            }
        }

        public bool GearPacked(string id) => !string.IsNullOrEmpty(id) && (spareId == id || PackedGear.Contains(id));

        public bool GearRetained(string id) => !string.IsNullOrEmpty(id) && nextRetainedGearId == id;

        public void UnpackGear(string id)
        {
            if (spareId == id)
                spareId = null;
            PackedGear.Remove(id);
            if (GearRetained(id))
                nextRetainedGearId = null;
        }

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
                healthRank = healthRank,
                defenseRank = defenseRank
            };
            loadout.trapPocket = CopySupply(nextTrapPocket);
            loadout.supplyPocket = CopySupply(nextSupplyPocket);
            Gear retainedGear = Copy(nextRetainedGearId);
            loadout.retained = retainedGear == null ? CopySupply(nextRetainedSupply) : CargoStack.ForGear(retainedGear);
            Gear spare = Copy(spareId);
            if (spare != null)
                loadout.AddGear(spare);
            foreach (string id in PackedGear)
                loadout.pack.Add(CargoStack.ForGear(Copy(id)));
            foreach (CargoStack supply in PackedSupplies)
                loadout.pack.Add(new CargoStack { kind = supply.kind, quantity = supply.quantity });
            return loadout;
        }

        private static CargoStack CopySupply(CargoStack supply) => supply == null ? null : new CargoStack
        {
            kind = supply.kind,
            quantity = supply.quantity
        };

        public void ClearCarriedSupplies()
        {
            PackedSupplies.Clear();
            nextTrapPocket = null;
            nextSupplyPocket = null;
            nextRetainedSupply = null;
        }

        public bool IsValid()
        {
            if (version != 1 || string.IsNullOrEmpty(profileId) || credits < 0 || experience < 0 || cloth < 0 || parts < 0 ||
                specimens < 0 || straps < 0 || heatCloth < 0 || springs < 0 ||
                clearCount < 0 || (briefedServices & ~((2 << (int)ServiceRole.Shop) - 1)) != 0 ||
                (clearedDistricts & ~((2 << CargoDistricts.Count) - 2)) != 0 ||
                revision < 0 || craftRandom == 0 || warehouse == null || dispatchedGear == null ||
                (settlement != null && !settlement.IsValid()))
                return false;
            var ids = new HashSet<string>();
            foreach (Gear item in warehouse)
            {
                if (item == null || !item.IsValid() || !ids.Add(item.id))
                    return false;
            }
            if (!StoredSupplies.TrueForAll(ValidSupply) || !PackedSupplies.TrueForAll(ValidSupply) || DraftPackUsed > packCapacity ||
                !AdditionalMaterials.TrueForAll(item => item != null && IsAdditionalMaterial(item.kind) && item.IsValid()) ||
                !PackedGear.TrueForAll(id => !string.IsNullOrEmpty(id) && ids.Contains(id)) ||
                !ValidSelection(weaponId, GearSlot.Weapon) || !ValidSelection(armorId, GearSlot.Armor) ||
                !ValidSelection(charmId, GearSlot.Charm) || (!string.IsNullOrEmpty(spareId) && !ids.Contains(spareId)) ||
                (!string.IsNullOrEmpty(nextRetainedGearId) && (!ids.Contains(nextRetainedGearId) || nextRetainedSupply != null)) ||
                !PrepareLoadout().IsValid())
                return false;
            if (!HasDispatch)
                return dispatchedGear.Count == 0;
            ExpeditionState active = ActiveRun();
            if (active == null || !active.IsValid(allowRebalancedHealth: true) || active.result != ExpeditionResult.Exploring || active.loadout == null)
                return false;
            return dispatchedGear.TrueForAll(ids.Contains) && new HashSet<string>(dispatchedGear).Count == dispatchedGear.Count;
        }

        private bool ValidSelection(string id, GearSlot slot) => string.IsNullOrEmpty(id) || FindGear(id)?.Slot == slot;
        private static bool ValidSupply(CargoStack item) => item != null && CampaignSupplyStorage.IsSupply(item.kind) && item.IsValid();
    }
}
