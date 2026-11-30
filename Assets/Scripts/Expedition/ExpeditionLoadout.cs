using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum GearSlot { Weapon, Armor, Charm }
    public enum GearKind { BasicTool, ServiceTool, SalvageTool, WorkVest, CrewBadge, HeatApron, LinkCharm }
    public enum GearRarity { Common, Uncommon, Rare }
    public enum CargoKind { Gear, Cloth, Parts, Specimen, Strap, HeatCloth, Spring, ClipTrap, DullingPowder }

    [Serializable]
    public sealed class Gear
    {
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

        public string Name => kind switch
        {
            GearKind.BasicTool => "Basic tool",
            GearKind.ServiceTool => "Retrieval pole",
            GearKind.SalvageTool => "Clearing rake",
            GearKind.WorkVest => "Impact work vest",
            GearKind.HeatApron => "Heat-resistant apron",
            GearKind.LinkCharm => "Link charm",
            _ => "Crew badge"
        };

        public string Label => kind == GearKind.BasicTool ? Name : $"{Name} · {rarity} +{level}";
        public int UpgradeLimit => kind == GearKind.BasicTool ? 0 : (int)rarity + 2;
        public int Value => ValueAt(level);
        public int Premium => PremiumAt(level);
        public int SalePrice => Value / 2;
        public int Attack => Slot == GearSlot.Weapon ? (kind == GearKind.BasicTool ? 2 : 2 + (int)rarity + level) : 0;
        public int Defense => Slot == GearSlot.Armor ? 1 + ((int)rarity + level) / 2 : 0;
        public int Health => Slot is GearSlot.Armor or GearSlot.Charm ? 1 + (int)rarity + level : 0;
        public int AttackAfterWaiting => kind == GearKind.CrewBadge ? 1 + (int)rarity : 0;
        public float ChainBonus => kind == GearKind.LinkCharm ? 0.25f + (int)rarity * 0.1f : 0f;
        public float Mitigation(bool environment) => (kind, environment) switch
        {
            (GearKind.WorkVest, false) => 0.35f,
            (GearKind.HeatApron, true) => 0.50f,
            _ => 0f
        };

        public int ValueAt(int rank)
        {
            int basis = kind switch
            {
                GearKind.ServiceTool => 50,
                GearKind.SalvageTool => 100,
                GearKind.WorkVest => 75,
                GearKind.HeatApron => 75,
                GearKind.CrewBadge or GearKind.LinkCharm => 40,
                _ => 0
            };
            return basis * (100 + 50 * (int)rarity) / 100 + rank * 10;
        }

        public int PremiumAt(int rank) => (ValueAt(rank) + 4) / 5;

        public bool IsValid() => !string.IsNullOrEmpty(id) && Enum.IsDefined(typeof(GearKind), kind) &&
            Enum.IsDefined(typeof(GearRarity), rarity) && level >= 0 && level <= UpgradeLimit &&
            (kind != GearKind.BasicTool || (!insured && rarity == GearRarity.Common));
    }

    [Serializable]
    public sealed class CargoStack
    {
        public CargoKind kind;
        public int quantity;
        [SerializeReference] public Gear gear;

        public const int MaterialStackLimit = 9;
        public string Label => kind == CargoKind.Gear ? gear.Label : $"{MaterialName(kind)} ×{quantity}";
        public static string MaterialName(CargoKind material) => material switch
        {
            CargoKind.HeatCloth => "Heat-resistant cloth",
            CargoKind.ClipTrap => "Clip trap",
            CargoKind.DullingPowder => "Dulling powder",
            _ => material.ToString()
        };
        public bool IsValid() => kind == CargoKind.Gear ? quantity == 1 && gear != null && gear.IsValid() :
            Enum.IsDefined(typeof(CargoKind), kind) && gear == null && quantity is > 0 and <= MaterialStackLimit;

        public static CargoStack ForGear(Gear item) => new() { kind = CargoKind.Gear, gear = item, quantity = 1 };
    }

    [Serializable]
    public sealed class ExpeditionLoadout
    {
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
        public int capacity = 6;
        public int attackRank;
        public int healthRank;

        public int Attack => (weapon?.Attack ?? 1) + attackRank;
        public int Defense => armor?.Defense ?? 0;
        public float Mitigation(bool environment) => armor?.Mitigation(environment) ?? 0f;
        public int MaxHealth => ExpeditionState.MaximumHealth + (armor?.Health ?? 0) + (charm?.Health ?? 0) + healthRank;

        public bool AddMaterial(CargoKind kind, int count)
        {
            if (kind == CargoKind.Gear || count <= 0 || count > CargoStack.MaterialStackLimit)
                return false;
            if (kind == CargoKind.ClipTrap && trapPocketUnlocked && AddToPocket(ref trapPocket, kind, count))
                return true;
            if (kind == CargoKind.DullingPowder && supplyPocketUnlocked && AddToPocket(ref supplyPocket, kind, count))
                return true;
            foreach (CargoStack item in pack)
            {
                if (item.kind != kind || item.quantity + count > CargoStack.MaterialStackLimit)
                    continue;
                item.quantity += count;
                return true;
            }
            if (pack.Count == capacity)
                return false;
            pack.Add(new CargoStack { kind = kind, quantity = count });
            return true;
        }

        private static bool AddToPocket(ref CargoStack pocket, CargoKind kind, int count)
        {
            if (pocket == null)
            {
                pocket = new CargoStack { kind = kind, quantity = count };
                return true;
            }
            if (pocket.quantity + count > CargoStack.MaterialStackLimit)
                return false;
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

        public bool SwapEquippedWithRetained(GearSlot slot)
        {
            Gear equipped = Equipped(slot);
            if (!retainUnlocked || (equipped == null && retained == null) ||
                (retained != null && (retained.kind != CargoKind.Gear || retained.gear.Slot != slot)))
                return false;
            Equip(slot, retained?.gear);
            retained = equipped == null ? null : CargoStack.ForGear(equipped);
            return true;
        }

        public bool EquipFromPack(int index)
        {
            if (index < 0 || index >= pack.Count || pack[index].kind != CargoKind.Gear)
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

        public bool SwapPackWithRetained(int index)
        {
            if (!retainUnlocked || index < 0 || index > pack.Count ||
                (index == pack.Count && (retained == null || pack.Count == capacity)))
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

        public IEnumerable<Gear> AllGear()
        {
            if (weapon != null) yield return weapon;
            if (armor != null) yield return armor;
            if (charm != null) yield return charm;
            if (retained?.gear != null) yield return retained.gear;
            foreach (CargoStack stack in pack)
            {
                if (stack.gear != null)
                    yield return stack.gear;
            }
        }

        public bool IsValid()
        {
            if (capacity is < 6 or > 12 || attackRank is < 0 or > 3 || healthRank is < 0 or > 3 ||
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
