using System.Collections.Generic;
using System.Linq;
using Dandelion.Prototype;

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

        private bool DropAvailableCargo(ExpeditionLoadout loadout, FieldCargoSlot source, int index)
        {
            var previouslyEquipped = new HashSet<string>(EquippedGear().Select(item => item.id));
            var ground = new GroundCargo { cell = State.player };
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
            ExpeditionItemChange change;
            if (item.isFormula)
            {
                if (State.hasTrialDrink)
                {
                    Message = "Already carrying a trial drink.";
                    return false;
                }
                State.hasTrialDrink = true;
                State.researchFormula = item.formula;
                change = new ExpeditionItemChange(item.formula, 1);
            }
            else if (item.stack.gear != null)
            {
                if (!loadout.AddGear(item.stack.gear))
                    return NoCargoSpace();
                if (item.stack.gear.id == State.dispatchId + "-salvage")
                    State.bossToolTaken = true;
                change = new ExpeditionItemChange(item.stack.gear.kind);
            }
            else
            {
                if (!loadout.AddMaterial(item.stack.kind, item.stack.quantity))
                    return NoCargoSpace();
                change = new ExpeditionItemChange(item.stack.kind, item.stack.quantity);
            }
            GroundItems.Remove(item);
            return PickedUp(change.Description, change);
        }
    }
}
