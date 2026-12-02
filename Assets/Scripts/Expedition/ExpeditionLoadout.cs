using System;
using System.Collections.Generic;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum GearSlot { Weapon, Armor, Charm }
    public enum GearKind { BasicTool, ServiceTool, SalvageTool, WorkVest, CrewBadge, HeatApron, LinkCharm }
    public enum GearRarity { Common, Uncommon, Rare }
    public enum CargoKind
    {
        Gear, Cloth, Parts, Specimen, Strap, HeatCloth, Spring, ClipTrap, DullingPowder, RecoveryPotion,
        CounterfeitRecoveryPotion, PalletDrivePin, RobotControlRelay
    }

    [Serializable]
    public sealed class Gear
    {
        private const int MaximumStoredRank = 99;

        public string id;
        public GearKind kind;
        public GearRarity rarity;
        public int level;
        public bool insured;

        public GearSlot Slot => kind switch
        {
            GearKind.WorkVest or GearKind.HeatApron => GearSlot.Armor,
            GearKind.CrewBadge or GearKind.LinkCharm => GearSlot.Charm,
            _ => GearSlot.Weapon
        };

        public string Name => GameText.Get($"gear.{kind}.name", kind switch
        {
            GearKind.BasicTool => "Holy Crowbar of Physics",
            GearKind.ServiceTool => "Retrieval pole",
            GearKind.SalvageTool => "Clearing rake",
            GearKind.WorkVest => "Holy Vest of Physics",
            GearKind.HeatApron => "Heat-resistant apron",
            GearKind.LinkCharm => "Link charm",
            _ => "Crew badge"
        });

        public string ColoredName => rarity switch
        {
            GearRarity.Uncommon => $"<color=#8DEB9C>{Name}</color>",
            GearRarity.Rare => $"<color=#83C7FF>{Name}</color>",
            _ => Name
        };

        public string Label => kind == GearKind.BasicTool ? ColoredName : $"{ColoredName} +{level}";
        private ItemCatalog.GearBalance Balance => ItemCatalog.Current.Balance(kind);
        private static ItemCatalog.EconomyBalance Economy => ItemCatalog.Current.Economy;

        public int UpgradeLimit => kind == GearKind.BasicTool ? 0 :
            Mathf.Clamp(Balance.upgradeLimit + Balance.extraRanksPerRarity * (int)rarity, 0, MaximumStoredRank);
        public int Value => ValueAt(level);
        public int Premium => PremiumAt(level);
        public int SalePrice => Value * Economy.resalePercent / 100;
        public int DismantleYield => Economy.dismantleParts + Economy.dismantlePartsPerRarity * (int)rarity + Economy.dismantlePartsPerRank * level;
        public int UpgradeParts => Economy.upgradeParts + Economy.upgradePartsPerRank * level;
        public int UpgradePremium => insured ? Mathf.Max(0, PremiumAt(level + 1) - Premium) : 0;
        public int Attack => Balance.attack + Balance.attackPerRarity * (int)rarity + Balance.attackPerRank * level;
        public int Defense => Balance.defense + (Balance.defenseStep > 0 ? ((int)rarity + level) / Balance.defenseStep : 0);
        public int Health => Balance.health + Balance.healthPerRarity * (int)rarity + Balance.healthPerRank * level;
        public float Mitigation(bool environment) => environment ? Balance.hazardProtection : Balance.directProtection;

        public int ValueAt(int rank) => Balance.creditValue * (100 + Economy.gearValueBonusPerRarity * (int)rarity) / 100 +
            rank * Economy.gearValuePerRank;

        public int PremiumAt(int rank) => kind == GearKind.BasicTool ? 0 : (ValueAt(rank) * Economy.insurancePercent + 99) / 100;

        public bool IsValid() => !string.IsNullOrEmpty(id) && Enum.IsDefined(typeof(GearKind), kind) &&
            Enum.IsDefined(typeof(GearRarity), rarity) && level is >= 0 and <= MaximumStoredRank &&
            (kind != GearKind.BasicTool || (level == 0 && !insured && rarity == GearRarity.Common));
    }

    [Serializable]
    public sealed class CargoStack
    {
        public CargoKind kind;
        public int quantity;
        [SerializeReference] public Gear gear;

        public const int MaximumStoredQuantity = 99;
        public string Label => kind == CargoKind.Gear ? gear.Label : $"{MaterialName(kind)} ×{quantity}";
        public static CargoKind ApparentKind(CargoKind kind) => kind == CargoKind.CounterfeitRecoveryPotion ? CargoKind.RecoveryPotion : kind;

        public static string MaterialName(CargoKind material) => GameText.Get($"cargo.{ApparentKind(material)}.name", material switch
        {
            CargoKind.HeatCloth => "Heat-resistant cloth",
            CargoKind.ClipTrap => "Clip trap",
            CargoKind.DullingPowder => "Dulling powder",
            CargoKind.RecoveryPotion or CargoKind.CounterfeitRecoveryPotion => "Recovery potion",
            CargoKind.PalletDrivePin => "Pallet drive pin",
            CargoKind.RobotControlRelay => "Robot control relay",
            _ => material.ToString()
        });
        public bool IsValid() => kind == CargoKind.Gear ? quantity == 1 && gear != null && gear.IsValid() :
            Enum.IsDefined(typeof(CargoKind), kind) && gear == null && quantity is > 0 and <= MaximumStoredQuantity;

        public static CargoStack ForGear(Gear item) => new() { kind = CargoKind.Gear, gear = item, quantity = 1 };
    }

    [Serializable]
    public sealed class ExpeditionLoadout
    {
        public const int InitialCapacity = 6;

        [SerializeReference] public Gear weapon;
        [SerializeReference] public Gear armor;
        [SerializeReference] public Gear charm;
        public List<CargoStack> pack = new();
        [SerializeReference] public CargoStack retained;
        [SerializeReference] public CargoStack trapPocket;
        [SerializeReference] public CargoStack supplyPocket;
        public bool retainUnlocked;
        public bool trapPocketUnlocked;
        public bool supplyPocketUnlocked;
        public int capacity = InitialCapacity;
        public int attackRank;
        public int healthRank;

        public int Attack => (weapon?.Attack ?? 1) + (armor?.Attack ?? 0) + (charm?.Attack ?? 0) + attackRank;
        public AttackPattern ResolveAttackPattern(AttackPattern fallback)
        {
            AttackPattern pattern = weapon != null ? ItemCatalog.Current.Pattern(weapon.kind) : null;
            return pattern != null ? pattern : fallback;
        }
        public int Defense => (weapon?.Defense ?? 0) + (armor?.Defense ?? 0) + (charm?.Defense ?? 0);
        public float Mitigation(bool environment) => Mathf.Clamp01((weapon?.Mitigation(environment) ?? 0f) +
            (armor?.Mitigation(environment) ?? 0f) + (charm?.Mitigation(environment) ?? 0f));
        public int MaxHealth => ExpeditionState.MaximumHealth + (weapon?.Health ?? 0) + (armor?.Health ?? 0) + (charm?.Health ?? 0) + healthRank;

        public bool AddMaterial(CargoKind kind, int count)
        {
            if (kind == CargoKind.Gear || !Enum.IsDefined(typeof(CargoKind), kind) || count <= 0 || count > CargoStack.MaximumStoredQuantity)
                return false;
            int limit = ItemCatalog.Current.StackLimit(kind);
            if (kind == CargoKind.ClipTrap && trapPocketUnlocked && AddToPocket(ref trapPocket, kind, count, limit))
                return true;
            if (kind == CargoKind.DullingPowder && supplyPocketUnlocked && AddToPocket(ref supplyPocket, kind, count, limit))
                return true;
            foreach (CargoStack item in pack)
            {
                if (item.kind != kind || item.quantity + count > limit)
                    continue;
                item.quantity += count;
                return true;
            }
            if (pack.Count + (count - 1) / limit + 1 > capacity)
                return false;
            while (count > 0)
            {
                int amount = Mathf.Min(count, limit);
                pack.Add(new CargoStack { kind = kind, quantity = amount });
                count -= amount;
            }
            return true;
        }

        private static bool AddToPocket(ref CargoStack pocket, CargoKind kind, int count, int limit)
        {
            if ((pocket?.quantity ?? 0) + count > limit)
                return false;
            if (pocket == null)
            {
                pocket = new CargoStack { kind = kind, quantity = count };
                return true;
            }
            pocket.quantity += count;
            return true;
        }

        public bool HasMaterial(CargoKind kind) =>
            trapPocket?.kind == kind || supplyPocket?.kind == kind || pack.Exists(item => item.kind == kind);

        public bool SpendMaterial(CargoKind kind)
        {
            if (trapPocket?.kind == kind)
                return SpendFromPocket(ref trapPocket);
            if (supplyPocket?.kind == kind)
                return SpendFromPocket(ref supplyPocket);
            int index = pack.FindIndex(item => item.kind == kind);
            if (index < 0)
                return false;
            if (--pack[index].quantity == 0)
                pack.RemoveAt(index);
            return true;
        }

        private static bool SpendFromPocket(ref CargoStack pocket)
        {
            if (--pocket.quantity == 0)
                pocket = null;
            return true;
        }

        public bool AddGear(Gear gear)
        {
            if (pack.Count == capacity)
                return false;
            pack.Add(CargoStack.ForGear(gear));
            return true;
        }

        public Gear Equipped(GearSlot slot) => slot switch { GearSlot.Weapon => weapon, GearSlot.Armor => armor, _ => charm };

        private void Equip(GearSlot slot, Gear item)
        {
            switch (slot)
            {
                case GearSlot.Weapon: weapon = item; break;
                case GearSlot.Armor: armor = item; break;
                case GearSlot.Charm: charm = item; break;
            }
        }

        public Gear RemoveEquipped(GearSlot slot)
        {
            Gear gear = Equipped(slot);
            Equip(slot, null);
            return gear;
        }

        public bool SwapEquippedWithRetained(GearSlot slot)
        {
            Gear equipped = Equipped(slot);
            if (!CanSwapEquippedWithRetained(slot))
                return false;
            Equip(slot, retained?.gear);
            retained = equipped == null ? null : CargoStack.ForGear(equipped);
            return true;
        }

        internal bool CanSwapEquippedWithRetained(GearSlot slot) => retainUnlocked &&
            (Equipped(slot) != null || retained != null) &&
            (retained == null || (retained.kind == CargoKind.Gear && retained.gear.Slot == slot));

        public bool EquipFromPack(int index)
        {
            if (!CanEquipFromPack(index))
                return false;
            Gear item = pack[index].gear;
            Gear equipped = Equipped(item.Slot);
            if (equipped == null)
                pack.RemoveAt(index);
            else
                pack[index] = CargoStack.ForGear(equipped);
            Equip(item.Slot, item);
            return true;
        }

        internal bool CanEquipFromPack(int index) => index >= 0 && index < pack.Count && pack[index].kind == CargoKind.Gear;

        public bool SwapPackWithRetained(int index)
        {
            if (!CanSwapPackWithRetained(index))
                return false;
            if (index == pack.Count)
            {
                pack.Add(retained);
                retained = null;
                return true;
            }
            CargoStack selected = pack[index];
            if (retained == null)
                pack.RemoveAt(index);
            else
                pack[index] = retained;
            retained = selected;
            return true;
        }

        internal bool CanSwapPackWithRetained(int index) => retainUnlocked && index >= 0 &&
            (index < pack.Count || (index == pack.Count && retained != null && pack.Count < capacity));

        public IEnumerable<Gear> EquippedGear()
        {
            if (weapon != null) yield return weapon;
            if (armor != null) yield return armor;
            if (charm != null) yield return charm;
        }

        public IEnumerable<Gear> AllGear()
        {
            foreach (Gear item in EquippedGear())
                yield return item;
            if (retained?.gear != null) yield return retained.gear;
            foreach (CargoStack stack in pack)
            {
                if (stack.gear != null)
                    yield return stack.gear;
            }
        }

        public bool IsValid()
        {
            if (capacity is < InitialCapacity or > 12 || attackRank is < 0 or > 3 || healthRank is < 0 or > 3 ||
                pack == null || pack.Count > capacity || (!retainUnlocked && retained != null) ||
                (retained != null && !retained.IsValid()) ||
                !ValidPocket(trapPocket, trapPocketUnlocked, CargoKind.ClipTrap) ||
                !ValidPocket(supplyPocket, supplyPocketUnlocked, CargoKind.DullingPowder) ||
                (weapon != null && weapon.Slot != GearSlot.Weapon) || (armor != null && armor.Slot != GearSlot.Armor) ||
                (charm != null && charm.Slot != GearSlot.Charm))
                return false;
            foreach (CargoStack stack in pack)
            {
                if (stack == null || !stack.IsValid())
                    return false;
            }
            var used = new HashSet<string>();
            foreach (Gear item in AllGear())
            {
                if (!item.IsValid() || !used.Add(item.id))
                    return false;
            }
            return true;
        }

        private static bool ValidPocket(CargoStack pocket, bool unlocked, CargoKind kind) =>
            pocket == null || (unlocked && pocket.kind == kind && pocket.IsValid());

        public void LimitHealth(ExpeditionState state) => state.health = Mathf.Min(state.health, MaxHealth);
    }

    public static class DeterministicRoll
    {
        public static int Next(ref int state, int exclusiveMaximum)
        {
            unchecked
            {
                uint next = (uint)state;
                next ^= next << 13;
                next ^= next >> 17;
                next ^= next << 5;
                state = (int)next;
                return (int)(next % (uint)exclusiveMaximum);
            }
        }
    }
}
