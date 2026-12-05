using System;
using System.Collections.Generic;
using Dandelion.Expedition;

namespace Dandelion.Campaign
{
    public static class CampaignSupplyStorage
    {
        public static bool IsSupply(CargoKind kind) => kind == CargoKind.ClipTrap || FieldConsumable.FitsSupplyPocket(kind);

        public static int Count(List<CargoStack> stacks, CargoKind kind)
        {
            int amount = 0;
            foreach (CargoStack stack in stacks)
                if (stack.kind == kind)
                    amount += stack.quantity;
            return amount;
        }

        public static bool CanMove(CampaignProgress progress, CargoKind kind, int quantity, bool toPack)
        {
            if (progress.HasDispatch || !IsSupply(kind) || quantity <= 0)
                return false;
            if (!toPack)
                return Count(progress.PackedSupplies, kind) >= quantity;
            if (Count(progress.StoredSupplies, kind) < quantity)
                return false;
            return PackRoom(progress, kind) >= quantity;
        }

        public static int PackRoom(CampaignProgress progress, CargoKind kind)
        {
            int limit = ItemCatalog.Current.StackLimit(kind);
            int room = (progress.packCapacity - progress.DraftPackUsed) * limit;
            foreach (CargoStack stack in progress.PackedSupplies)
                if (stack.kind == kind)
                    room += Math.Max(0, limit - stack.quantity);
            return room;
        }

        public static bool Buy(CampaignProgress progress, CargoKind kind, int quantity, bool toPack)
        {
            int price = ItemCatalog.Current.ShopPrice(kind);
            long total = (long)price * quantity;
            if (progress.HasDispatch || !IsSupply(kind) || price <= 0 || quantity is <= 0 or > CargoStack.MaximumStoredQuantity ||
                total > progress.credits || (toPack && PackRoom(progress, kind) < quantity))
                return false;
            Add(toPack ? progress.PackedSupplies : progress.StoredSupplies, kind, quantity,
                toPack ? ItemCatalog.Current.StackLimit(kind) : CargoStack.MaximumStoredQuantity);
            progress.credits -= (int)total;
            return true;
        }

        public static bool Move(CampaignProgress progress, CargoKind kind, int quantity, bool toPack)
        {
            if (!CanMove(progress, kind, quantity, toPack))
                return false;
            List<CargoStack> source = toPack ? progress.StoredSupplies : progress.PackedSupplies;
            List<CargoStack> destination = toPack ? progress.PackedSupplies : progress.StoredSupplies;
            Remove(source, kind, quantity);
            Add(destination, kind, quantity, toPack ? ItemCatalog.Current.StackLimit(kind) : CargoStack.MaximumStoredQuantity);
            return true;
        }

        public static long TradeReturn(CargoKind kind, int quantity, bool dismantle)
        {
            ItemCatalog catalog = ItemCatalog.Current;
            int unit = dismantle ? catalog.DismantleParts(kind) : catalog.ResalePrice(kind);
            return (long)unit * quantity;
        }

        public static bool Trade(CampaignProgress progress, CargoKind kind, int quantity, bool fromPack, bool dismantle)
        {
            List<CargoStack> source = fromPack ? progress.PackedSupplies : progress.StoredSupplies;
            long amount = TradeReturn(kind, quantity, dismantle);
            int balance = dismantle ? progress.parts : progress.credits;
            if (progress.HasDispatch || !IsSupply(kind) || quantity <= 0 || Count(source, kind) < quantity ||
                amount <= 0 || amount + balance > int.MaxValue)
                return false;
            Remove(source, kind, quantity);
            if (dismantle)
                progress.parts += (int)amount;
            else
                progress.credits += (int)amount;
            return true;
        }

        internal static void Remove(List<CargoStack> source, CargoKind kind, int quantity)
        {
            int remaining = quantity;
            for (int index = source.Count - 1; index >= 0 && remaining > 0; index--)
            {
                CargoStack stack = source[index];
                if (stack.kind != kind)
                    continue;
                int moved = Math.Min(stack.quantity, remaining);
                remaining -= moved;
                stack.quantity -= moved;
                if (stack.quantity == 0)
                    source.RemoveAt(index);
            }
        }

        internal static CargoStack Pocket(CampaignProgress progress, FieldCargoSlot slot) => slot switch
        {
            FieldCargoSlot.TrapPocket => progress.nextTrapPocket,
            FieldCargoSlot.SupplyPocket => progress.nextSupplyPocket,
            FieldCargoSlot.Retained => progress.nextRetainedSupply,
            _ => null
        };

        internal static bool StorePocket(CampaignProgress progress, FieldCargoSlot slot, CargoKind kind)
        {
            CargoStack stack = Pocket(progress, slot);
            if (progress.HasDispatch || stack == null || stack.kind != kind || !IsSupply(kind))
                return false;
            Deposit(progress, stack);
            switch (slot)
            {
                case FieldCargoSlot.TrapPocket: progress.nextTrapPocket = null; break;
                case FieldCargoSlot.SupplyPocket: progress.nextSupplyPocket = null; break;
                case FieldCargoSlot.Retained: progress.nextRetainedSupply = null; break;
            }
            return true;
        }

        public static void Deposit(CampaignProgress progress, CargoStack stack) =>
            Add(progress.StoredSupplies, stack.kind, stack.quantity, CargoStack.MaximumStoredQuantity);

        internal static void Add(List<CargoStack> stacks, CargoKind kind, int quantity, int limit)
        {
            foreach (CargoStack stack in stacks)
            {
                if (stack.kind != kind || stack.quantity >= limit)
                    continue;
                int moved = Math.Min(limit - stack.quantity, quantity);
                stack.quantity += moved;
                quantity -= moved;
                if (quantity == 0)
                    return;
            }
            while (quantity > 0)
            {
                int moved = Math.Min(quantity, limit);
                stacks.Add(new CargoStack { kind = kind, quantity = moved });
                quantity -= moved;
            }
        }
    }
}
