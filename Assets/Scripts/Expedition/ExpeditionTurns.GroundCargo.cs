using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum FieldCargoSlot { Equipped, Backpack, Retained, TrapPocket, SupplyPocket, TrialDrink }

    public sealed partial class ExpeditionTurns
    {
        private List<GroundCargo> GroundItems => Current.groundCargo ??= new List<GroundCargo>();

        private GroundCargo GroundCargoHere() => GroundItems.Find(item => item.cell == State.player);

        private void DropEnemyMaterials(EnemyProgress enemy)
        {
            if (State.loadout == null)
                return;
            ItemCatalog catalog = ItemCatalog.Current;
            if (State.layoutRevision == 2 && catalog.BossDrop(enemy.kind) is GearKind reward && reward != GearKind.BasicTool)
            {
                string id = enemy.kind == EnemyKind.GiantShawarma ? State.dispatchId + "-salvage" :
                    $"{State.dispatchId}-boss-{State.floor}-{enemy.placement}";
                GroundItems.Add(new GroundCargo
                {
                    cell = enemy.position,
                    stack = CargoStack.ForGear(new Gear { id = id, kind = reward, rarity = GearRarity.Uncommon })
                });
            }
            if (catalog.Drops(enemy.kind) is not ItemCatalog.EnemyDrop[] drops)
                return;
            enemy.lootTaken = true;
            foreach (ItemCatalog.EnemyDrop drop in drops)
            {
                if (drop.kind == CargoKind.Gear || !System.Enum.IsDefined(typeof(CargoKind), drop.kind) || drop.quantity <= 0 ||
                    !Chance(drop.chance))
                    continue;
                GroundItems.Add(new GroundCargo
                {
                    cell = enemy.position,
                    stack = new CargoStack { kind = drop.kind, quantity = System.Math.Min(drop.quantity, CargoStack.MaximumStoredQuantity) }
                });
            }
        }

        public bool UnequipGear(GearSlot slot)
        {
            ExpeditionLoadout loadout = State.loadout;
            Gear gear = loadout?.Equipped(slot);
            if (State.result != ExpeditionResult.Exploring || gear == null || loadout.pack.Count >= loadout.capacity)
                return false;
            var previouslyEquipped = new HashSet<string>(EquippedGear().Select(item => item.id));
            return PlayerOpportunity(() =>
            {
                loadout.RemoveEquipped(slot);
                loadout.AddGear(gear);
                CompleteInventoryChange(previouslyEquipped, "Equipment changed.");
                return true;
            }, true);
        }

        public bool DropCargo(FieldCargoSlot source, int index)
        {
            ExpeditionLoadout loadout = State.loadout;
            if (State.result != ExpeditionResult.Exploring || loadout == null)
                return false;

            bool hasCargo = source switch
            {
                FieldCargoSlot.TrialDrink => State.hasTrialDrink,
                FieldCargoSlot.Equipped => index is >= 0 and <= 2 && loadout.Equipped((GearSlot)index) != null,
                FieldCargoSlot.Backpack => index >= 0 && index < loadout.pack.Count,
                FieldCargoSlot.Retained => loadout.retained != null,
                FieldCargoSlot.TrapPocket => loadout.trapPocket != null,
                FieldCargoSlot.SupplyPocket => loadout.supplyPocket != null,
                _ => false
            };
            return hasCargo && PlayerOpportunity(() => DropAvailableCargo(loadout, source, index), true);
        }

        // 背包選擇合法的移入或交換時，使用 PlayerOpportunity 結算一回合。
        public bool TransferToSupplyPocket(int packIndex)
        {
            ExpeditionLoadout loadout = State.loadout;
            if (State.result != ExpeditionResult.Exploring || loadout == null || loadout.SupplyPocketTransferAmount(packIndex) == 0)
                return false;
            return PlayerOpportunity(() =>
            {
                if (!loadout.TransferToSupplyPocket(packIndex))
                    return false;
                Message = GameText.Get("cargo.supplyMoved", "Supply pocket updated.");
                return true;
            }, true);
        }

        private bool DropAvailableCargo(ExpeditionLoadout loadout, FieldCargoSlot source, int index)
        {
            var previouslyEquipped = new HashSet<string>(EquippedGear().Select(item => item.id));
            var ground = new GroundCargo { cell = State.player, wasCarried = true };
            if (source == FieldCargoSlot.TrialDrink)
            {
                ground.isFormula = true;
                ground.formula = State.researchFormula;
                State.hasTrialDrink = false;
            }
            else
            {
                ground.stack = TakeCargo(loadout, source, index);
                if (ground.stack == null)
                    return false;
            }
            GroundItems.Add(ground);
            CompleteInventoryChange(previouslyEquipped, "Cargo placed on the ground.", announceDrop: true);
            return true;
        }

        private static CargoStack TakeCargo(ExpeditionLoadout loadout, FieldCargoSlot source, int index)
        {
            switch (source)
            {
                case FieldCargoSlot.Equipped when index is >= 0 and <= 2:
                    Gear gear = loadout.RemoveEquipped((GearSlot)index);
                    return gear == null ? null : CargoStack.ForGear(gear);
                case FieldCargoSlot.Backpack when index >= 0 && index < loadout.pack.Count:
                    CargoStack item = loadout.pack[index];
                    loadout.pack.RemoveAt(index);
                    return item;
                case FieldCargoSlot.Retained: return Remove(ref loadout.retained);
                case FieldCargoSlot.TrapPocket: return Remove(ref loadout.trapPocket);
                case FieldCargoSlot.SupplyPocket: return Remove(ref loadout.supplyPocket);
                default: return null;
            }
        }

        private static CargoStack Remove(ref CargoStack slot)
        {
            CargoStack item = slot;
            slot = null;
            return item;
        }

        private void CompleteInventoryChange(HashSet<string> previouslyEquipped, string message, bool announceDrop = false)
        {
            State.loadout.LimitHealth(State);
            EquipNewGear(previouslyEquipped);
            Message = message;
            if (announceDrop)
                Emit(RoomCue.Box, State.player, message);
        }

        private bool CollectGroundCargo(GroundCargo item = null)
        {
            item ??= GroundCargoHere();
            ExpeditionLoadout loadout = State.loadout;
            if (item == null || loadout == null)
                return false;
            ExpeditionItemChange change = DropChange(item);
            if (!item.isFormula)
                return CollectOfferedCargo(new FieldPickup(ExpeditionInteraction.GroundCargo, change, item), null);
            if (State.hasTrialDrink)
            {
                Message = "Already carrying a trial drink.";
                return false;
            }
            State.hasTrialDrink = true;
            State.researchFormula = item.formula;
            GroundItems.Remove(item);
            return PickedUp(change.Description, change);
        }

        internal int PickupRemainder(ExpeditionItemChange item)
        {
            ExpeditionLoadout loadout = State.loadout;
            if (loadout == null)
                return 0;
            return item.type switch
            {
                ExpeditionItemType.Material => Mathf.Max(0, item.amount - loadout.MaterialRoom((CargoKind)item.itemId)),
                ExpeditionItemType.Gear when loadout.pack.Count >= loadout.capacity => 1,
                _ => 0
            };
        }

        internal IEnumerable<(FieldCargoSlot Slot, int Index, CargoStack Cargo)> PickupReplacements(ExpeditionItemChange item)
        {
            ExpeditionLoadout loadout = State.loadout;
            if (PickupRemainder(item) == 0)
                yield break;
            for (int index = 0; index < loadout.pack.Count; index++)
                if (item.type == ExpeditionItemType.Gear || loadout.pack[index].kind != (CargoKind)item.itemId)
                    yield return (FieldCargoSlot.Backpack, index, loadout.pack[index]);
            if (item.type == ExpeditionItemType.Material && FieldConsumable.FitsSupplyPocket((CargoKind)item.itemId) &&
                loadout.supplyPocketUnlocked && loadout.supplyPocket != null && loadout.supplyPocket.kind != (CargoKind)item.itemId)
                yield return (FieldCargoSlot.SupplyPocket, 0, loadout.supplyPocket);
        }

        private bool CollectOfferedCargo(FieldPickup offer, (FieldCargoSlot Slot, int Index)? replacement)
        {
            ExpeditionLoadout loadout = State.loadout;
            ExpeditionItemChange item = offer.Item;
            if (replacement is { } target && !PickupReplacements(item).Any(option => (option.Slot, option.Index) == target))
                return false;

            Gear gear = item.type != ExpeditionItemType.Gear ? null : offer.Dropped?.stack.gear ?? new Gear
            {
                id = State.dispatchId + "-salvage",
                kind = GearKind.SalvageTool,
                rarity = GearRarity.Uncommon
            };
            CargoKind kind = (CargoKind)item.itemId;
            int packed = gear != null ? (loadout.AddGear(gear) ? 1 : 0) : loadout.PackMaterial(kind, item.amount);
            if (packed < item.amount && replacement is { } slot)
            {
                CargoStack removed = TakeCargo(loadout, slot.Slot, slot.Index);
                GroundItems.Add(new GroundCargo { cell = State.player, stack = removed, wasCarried = true });
                if (gear != null)
                {
                    loadout.AddGear(gear);
                    packed = 1;
                }
                else
                {
                    int amount = Mathf.Min(item.amount - packed, ItemCatalog.Current.StackLimit(kind));
                    var stack = new CargoStack { kind = kind, quantity = amount };
                    if (slot.Slot == FieldCargoSlot.SupplyPocket)
                        loadout.supplyPocket = stack;
                    else
                        loadout.pack.Insert(slot.Index, stack);
                    packed += amount;
                }
            }
            if (packed == 0)
                return NoCargoSpace();

            if (offer.Dropped != null)
            {
                if (packed == item.amount)
                    GroundItems.Remove(offer.Dropped);
                else
                    offer.Dropped.stack.quantity -= packed;
            }
            else if (packed < item.amount)
                GroundItems.Add(new GroundCargo { cell = State.player, stack = new CargoStack { kind = kind, quantity = item.amount - packed } });

            switch (offer.Kind)
            {
                case ExpeditionInteraction.FieldSupply: MarkFieldSupplyTaken(kind); break;
                case ExpeditionInteraction.Cloth: Current.clothTaken = true; break;
                case ExpeditionInteraction.RegionalCargo: Current.specialtyTaken = true; break;
                case ExpeditionInteraction.EncounterLoot: offer.Enemy.lootTaken = true; break;
            }
            if (gear?.id == State.dispatchId + "-salvage")
                State.bossToolTaken = true;
            item.amount = packed;
            return PickedUp(item.Description, item);
        }
    }
}
