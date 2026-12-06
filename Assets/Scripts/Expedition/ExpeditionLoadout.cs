using System;
using System.Collections.Generic;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum GearSlot { Weapon, Armor, Charm }
    public enum GearKind
    {
        BasicTool = 0, ServiceTool = 1, SalvageTool = 2, WorkVest = 3, CrewBadge = 4, HeatApron = 5, LinkCharm = 6,
        SnowLeopardClaw = 7, JellyFoamNozzle = 8, LiveRecoveryNet = 9, ScrapBat = 10, OverdueStamp = 11, DualExtendingPole = 12,
        BubbleSuit = 13, StocktakeStatue = 14, OriginalBoxSuit = 15, ClearanceVest = 16, SidestepKneepads = 17, KimchiSuit = 18, OversizePlushSuit = 19,
        LittleJoy = 20, VoucherCase = 21, PunchCard = 22, HereCompass = 23, SubstituteBadge = 24
    }
    public enum GearRarity { Common, Uncommon, Rare }
    public enum CargoKind
    {
        Gear = 0, Cloth = 1, Parts = 2, Specimen = 3, Strap = 4, HeatCloth = 5, Spring = 6, ClipTrap = 7, DullingPowder = 8, RecoveryPotion = 9,
        CounterfeitRecoveryPotion = 10, PalletDrivePin = 11, RobotControlRelay = 12,
        LifelineTea = 13, LikeNewSpray = 14, ScreamingRabbitHerb = 15, ComplaintTape = 16, ExitLamp = 17, OversizeWeight = 18, BloatedHerring = 19,
        SofteningPowder = 20, StaticFoamBall = 21, ChickenDown = 22, GreaseproofFilm = 23, InsulatingFilling = 24, AnomalySeal = 25, MisprintedReceipt = 26,
        CounterfeitLifelineTea = 27, CounterfeitLikeNewSpray = 28, CounterfeitComplaintTape = 29,
        CounterfeitExitLamp = 30, CounterfeitBloatedHerring = 31, CounterfeitSofteningPowder = 32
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
            GearKind.WorkVest or GearKind.HeatApron or GearKind.BubbleSuit or GearKind.StocktakeStatue or
                GearKind.OriginalBoxSuit or GearKind.ClearanceVest or GearKind.SidestepKneepads or GearKind.KimchiSuit or
                GearKind.OversizePlushSuit => GearSlot.Armor,
            GearKind.CrewBadge or GearKind.LinkCharm or GearKind.LittleJoy or GearKind.VoucherCase or
                GearKind.PunchCard or GearKind.HereCompass or GearKind.SubstituteBadge => GearSlot.Charm,
            _ => ItemCatalog.IsAuthored((int)kind) ? ItemCatalog.Current.AuthoredSlot(kind) : GearSlot.Weapon
        };

        public string Name => GameText.Get($"gear.{kind}.name", kind switch
        {
            GearKind.BasicTool => "Holy Crowbar of Physics",
            GearKind.ServiceTool => "Retrieval pole",
            GearKind.SalvageTool => "Clearing rake",
            GearKind.WorkVest => "Holy Vest of Physics",
            GearKind.HeatApron => "Heat-resistant apron",
            GearKind.LinkCharm => "Link charm",
            GearKind.CrewBadge => "Crew badge",
            GearKind.SnowLeopardClaw => "雪豹催單爪",
            GearKind.JellyFoamNozzle => "果凍泡沫噴頭",
            GearKind.LiveRecoveryNet => "活體回收網",
            GearKind.ScrapBat => "報廢品全壘打棒",
            GearKind.OverdueStamp => "逾期退貨章",
            GearKind.DualExtendingPole => "定海伸縮桿",
            GearKind.BubbleSuit => "易碎品泡泡衣",
            GearKind.StocktakeStatue => "盤點石像服",
            GearKind.OriginalBoxSuit => "原箱出勤服",
            GearKind.ClearanceVest => "清倉紅標背心",
            GearKind.SidestepKneepads => "閃身步護膝",
            GearKind.KimchiSuit => "泡菜罈防漏裝",
            GearKind.OversizePlushSuit => "超材積絨偶裝",
            GearKind.LittleJoy => "小確幸時刻",
            GearKind.VoucherCase => "異常收容匣・補給券",
            GearKind.PunchCard => "連打集點卡",
            GearKind.HereCompass => "「您在這裡」羅盤",
            GearKind.SubstituteBadge => "替身名牌",
            _ => kind.ToString()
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

        public bool IsValid() => !string.IsNullOrEmpty(id) && ItemCatalog.IsGear(kind) &&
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
        public static CargoKind ApparentKind(CargoKind kind) => kind switch
        {
            CargoKind.CounterfeitRecoveryPotion => CargoKind.RecoveryPotion,
            CargoKind.CounterfeitLifelineTea => CargoKind.LifelineTea,
            CargoKind.CounterfeitLikeNewSpray => CargoKind.LikeNewSpray,
            CargoKind.CounterfeitComplaintTape => CargoKind.ComplaintTape,
            CargoKind.CounterfeitExitLamp => CargoKind.ExitLamp,
            CargoKind.CounterfeitBloatedHerring => CargoKind.BloatedHerring,
            CargoKind.CounterfeitSofteningPowder => CargoKind.SofteningPowder,
            _ => kind
        };

        public static bool IsCounterfeit(CargoKind kind) => ApparentKind(kind) != kind;

        public static string MaterialName(CargoKind material) => GameText.Get($"cargo.{ApparentKind(material)}.name", material switch
        {
            CargoKind.HeatCloth => "Heat-resistant cloth",
            CargoKind.ClipTrap => "Clip trap",
            CargoKind.DullingPowder => "Dulling powder",
            CargoKind.RecoveryPotion or CargoKind.CounterfeitRecoveryPotion => "Recovery potion",
            CargoKind.LifelineTea => "加大杯續命茶",
            CargoKind.LikeNewSpray => "如新出貨噴霧",
            CargoKind.ScreamingRabbitHerb => "怪叫兔子草",
            CargoKind.ComplaintTape => "奧客錄音帶",
            CargoKind.ExitLamp => "緊急出口照明燈",
            CargoKind.OversizeWeight => "超材積砝碼",
            CargoKind.BloatedHerring => "膨罐臭鯡魚",
            CargoKind.SofteningPowder => "綿綿軟筋散",
            CargoKind.StaticFoamBall => "靜電泡棉球",
            CargoKind.ChickenDown => "四腿雞絨羽",
            CargoKind.GreaseproofFilm => "耐油捲膜",
            CargoKind.InsulatingFilling => "保冷填棉",
            CargoKind.AnomalySeal => "異常封條",
            CargoKind.MisprintedReceipt => "錯印回執",
            CargoKind.PalletDrivePin => "Pallet drive pin",
            CargoKind.RobotControlRelay => "Robot control relay",
            _ => material.ToString()
        });
        public bool IsValid() => kind == CargoKind.Gear ? quantity == 1 && gear != null && gear.IsValid() :
            ItemCatalog.IsCargo(kind) && gear == null && quantity is > 0 and <= MaximumStoredQuantity;

        public static CargoStack ForGear(Gear item) => new() { kind = CargoKind.Gear, gear = item, quantity = 1 };
    }

    public enum TrainingAbility { Attack, Health, Defense }

    [Serializable]
    public sealed class ExpeditionLoadout
    {
        public const int InitialCapacity = 6;
        public const int MaximumCapacity = 12;
        public const int MaximumTrainingRank = 20;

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
        public int defenseRank;

        public int Attack => (weapon?.Attack ?? 1) + (armor?.Attack ?? 0) + (charm?.Attack ?? 0) +
            attackRank * ItemCatalog.Current.Economy.attackTrainingGain;
        public AttackPattern ResolveAttackPattern(AttackPattern fallback)
        {
            AttackPattern pattern = weapon != null ? ItemCatalog.Current.Pattern(weapon.kind) : null;
            return pattern != null ? pattern : fallback;
        }
        public int Defense => (weapon?.Defense ?? 0) + (armor?.Defense ?? 0) + (charm?.Defense ?? 0) +
            defenseRank * ItemCatalog.Current.Economy.defenseTrainingGain;
        public float Mitigation(bool environment) => Mathf.Clamp01((weapon?.Mitigation(environment) ?? 0f) +
            (armor?.Mitigation(environment) ?? 0f) + (charm?.Mitigation(environment) ?? 0f));
        public int MaxHealth => ExpeditionState.MaximumHealth + (weapon?.Health ?? 0) + (armor?.Health ?? 0) + (charm?.Health ?? 0) +
            healthRank * ItemCatalog.Current.Economy.healthTrainingGain;

        public bool AddMaterial(CargoKind kind, int count)
        {
            if (!ValidMaterialQuantity(kind, count) || MaterialRoom(kind) < count)
                return false;
            PackMaterial(kind, count);
            return true;
        }

        private static bool ValidMaterialQuantity(CargoKind kind, int count) =>
            kind != CargoKind.Gear && ItemCatalog.IsCargo(kind) && count is > 0 and <= CargoStack.MaximumStoredQuantity;

        internal int MaterialRoom(CargoKind kind)
        {
            int limit = ItemCatalog.Current.StackLimit(kind);
            int room = (capacity - pack.Count) * limit;
            if (kind == CargoKind.ClipTrap && trapPocketUnlocked)
                room += StackRoom(trapPocket, kind, limit);
            if (supplyPocketUnlocked && FieldConsumable.FitsSupplyPocket(kind))
                room += StackRoom(supplyPocket, kind, limit);
            foreach (CargoStack item in pack)
                if (item.kind == kind)
                    room += StackRoom(item, kind, limit);
            return room;
        }

        internal int PackMaterial(CargoKind kind, int count)
        {
            if (!ValidMaterialQuantity(kind, count))
                return 0;
            int remaining = count;
            int limit = ItemCatalog.Current.StackLimit(kind);
            if (kind == CargoKind.ClipTrap && trapPocketUnlocked)
                remaining -= FillStack(ref trapPocket, kind, remaining, limit);
            if (supplyPocketUnlocked && FieldConsumable.FitsSupplyPocket(kind))
                remaining -= FillStack(ref supplyPocket, kind, remaining, limit);
            foreach (CargoStack item in pack)
            {
                int amount = Mathf.Min(remaining, StackRoom(item, kind, limit));
                item.quantity += amount;
                remaining -= amount;
            }
            while (remaining > 0 && pack.Count < capacity)
            {
                int amount = Mathf.Min(remaining, limit);
                pack.Add(new CargoStack { kind = kind, quantity = amount });
                remaining -= amount;
            }
            return count - remaining;
        }

        private static int StackRoom(CargoStack stack, CargoKind kind, int limit) =>
            stack == null ? limit : stack.kind == kind ? Mathf.Max(0, limit - stack.quantity) : 0;

        private static int FillStack(ref CargoStack stack, CargoKind kind, int count, int limit)
        {
            int amount = Mathf.Min(count, StackRoom(stack, kind, limit));
            if (amount == 0)
                return 0;
            stack ??= new CargoStack { kind = kind };
            stack.quantity += amount;
            return amount;
        }

        // 先算出可移入的數量，背包按鈕與實際交換使用相同的判斷。
        internal int SupplyPocketTransferAmount(int packIndex)
        {
            if (!supplyPocketUnlocked || packIndex < 0 || packIndex >= pack.Count)
                return 0;
            CargoStack stack = pack[packIndex];
            if (!FieldConsumable.FitsSupplyPocket(stack.kind))
                return 0;
            int limit = ItemCatalog.Current.StackLimit(stack.kind);
            if (supplyPocket == null || supplyPocket.kind == stack.kind)
                return Mathf.Min(stack.quantity, StackRoom(supplyPocket, stack.kind, limit));
            // 換出品使用被換入的背包欄位。舊存檔可能帶有超過目前上限的整疊。
            return stack.quantity <= limit && supplyPocket.quantity <= ItemCatalog.Current.StackLimit(supplyPocket.kind)
                ? stack.quantity : 0;
        }

        internal bool TransferToSupplyPocket(int packIndex)
        {
            int amount = SupplyPocketTransferAmount(packIndex);
            if (amount == 0)
                return false;
            CargoStack incoming = pack[packIndex];
            if (supplyPocket != null && supplyPocket.kind != incoming.kind)
            {
                pack[packIndex] = supplyPocket;
                supplyPocket = incoming;
                return true;
            }
            FillStack(ref supplyPocket, incoming.kind, amount, ItemCatalog.Current.StackLimit(incoming.kind));
            incoming.quantity -= amount;
            if (incoming.quantity == 0)
                pack.RemoveAt(packIndex);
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
            if (capacity is < InitialCapacity or > MaximumCapacity || attackRank is < 0 or > MaximumTrainingRank || healthRank is < 0 or > MaximumTrainingRank ||
                defenseRank is < 0 or > MaximumTrainingRank ||
                pack == null || pack.Count > capacity || (!retainUnlocked && retained != null) ||
                (retained != null && !retained.IsValid()) ||
                !ValidPocket(trapPocket, trapPocketUnlocked, CargoKind.ClipTrap) ||
                (supplyPocket != null && (!supplyPocketUnlocked || !FieldConsumable.FitsSupplyPocket(supplyPocket.kind) || !supplyPocket.IsValid())) ||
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
