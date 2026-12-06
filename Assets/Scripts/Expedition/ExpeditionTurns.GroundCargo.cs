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
        private bool pendingDropRelocation;
        private static readonly Vector2Int[] DropSearchSteps =
        {
            Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left,
            Vector2Int.one, new(1, -1), -Vector2Int.one, new(-1, 1)
        };

        private GroundCargo GroundCargoHere() => Board.ReservesDropCell(State.player) ? null :
            GroundItems.Find(item => item.cell == State.player);

        private static Vector2Int EnemyLootCell(EnemyProgress enemy) => enemy.lootRelocated ? enemy.lootCell : enemy.position;

        private bool CanUseGroundDropCell(Vector2Int cell) =>
            !Board.Blocks(cell) && !Board.ReservesDropCell(cell) && !HasCrate(cell) && EnemyAt(cell) == null;

        private Vector2Int? GroundDropCell(Vector2Int origin) => CanUseGroundDropCell(origin) ? origin :
            FindReachableDropCell(origin, avoidTraffic: true) ?? FindReachableDropCell(origin, avoidTraffic: false);

        // 從玩家格開始走訪，每個距離相同的候選格先取玩家較容易到達的一側。
        private Vector2Int? FindReachableDropCell(Vector2Int origin, bool avoidTraffic)
        {
            var visited = new HashSet<Vector2Int> { State.player };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(State.player);
            Vector2Int? nearest = null;
            int closest = int.MaxValue;
            while (queue.Count > 0)
            {
                Vector2Int cell = queue.Dequeue();
                int distance = GridGeometry.Distance(origin, cell);
                if (distance < closest && cell != Board.Hazard && !Current.Traps.Contains(cell) &&
                    Current.timedTrap?.cell != cell && CanUseGroundDropCell(cell))
                {
                    if (distance <= 1)
                        return cell;
                    nearest = cell;
                    closest = distance;
                }
                foreach (Vector2Int step in DropSearchSteps)
                {
                    Vector2Int next = cell + step;
                    if (!visited.Contains(next) && (!ReturnRouteSealed || Board.InBossArea(next)) &&
                        (!avoidTraffic || (!HasCrate(next) && EnemyAt(next) == null)) &&
                        GridGeometry.CanStep(cell, next, Board.Blocks))
                    {
                        visited.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }
            return nearest;
        }

        // 讀取舊存檔及進入樓層時移開互動格上的貨物。暫時沒有空間時等下回合再找。
        private void RelocateReservedLoot()
        {
            pendingDropRelocation = false;
            foreach (GroundCargo cargo in GroundItems)
                if (Board.ReservesDropCell(cargo.cell))
                    cargo.cell = RelocateLoot(cargo.cell);
            foreach (EnemyProgress enemy in Current.enemies)
            {
                if (!HasEnemyLoot(enemy) && !(State.layoutRevision != 2 && State.bossDefeated && !State.bossToolTaken &&
                    enemy.kind == EnemyKind.GiantShawarma && enemy.health == 0))
                    continue;
                Vector2Int origin = EnemyLootCell(enemy);
                if (Board.ReservesDropCell(origin))
                {
                    enemy.lootCell = RelocateLoot(origin);
                    enemy.lootRelocated = true;
                }
            }
        }

        private Vector2Int RelocateLoot(Vector2Int origin)
        {
            Vector2Int? cell = GroundDropCell(origin);
            pendingDropRelocation |= !cell.HasValue;
            return cell ?? origin;
        }

        private void DropEnemyMaterials(EnemyProgress enemy)
        {
            if (State.loadout == null && enemy.kind != EnemyKind.GiantShawarma)
                return;
            Vector2Int cell = RelocateLoot(enemy.position);
            enemy.lootRelocated = cell != enemy.position;
            enemy.lootCell = cell;
            if (State.loadout == null)
                return;
            ItemCatalog catalog = ItemCatalog.Current;
            if (State.layoutRevision == 2 && catalog.BossDrop(enemy.kind) is GearKind reward && reward != GearKind.BasicTool)
            {
                string id = enemy.kind == EnemyKind.GiantShawarma ? State.dispatchId + "-salvage" :
                    $"{State.dispatchId}-boss-{State.floor}-{enemy.placement}";
                GroundItems.Add(new GroundCargo
                {
                    cell = cell,
                    stack = CargoStack.ForGear(new Gear { id = id, kind = reward, rarity = GearRarity.Uncommon })
                });
            }
            if (catalog.Drops(enemy.kind) is not ItemCatalog.EnemyDrop[] drops)
                return;
            enemy.lootTaken = true;
            foreach (ItemCatalog.EnemyDrop drop in drops)
            {
                if (drop.kind == CargoKind.Gear || !ItemCatalog.IsCargo(drop.kind) || drop.quantity <= 0 ||
                    !Chance(drop.chance))
                    continue;
                GroundItems.Add(new GroundCargo
                {
                    cell = cell,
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
            if (GroundDropCell(State.player) is not Vector2Int dropCell)
                return NoGroundDropSpace();
            var previouslyEquipped = new HashSet<string>(EquippedGear().Select(item => item.id));
            var ground = new GroundCargo { cell = dropCell, wasCarried = true };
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
            CompleteInventoryChange(previouslyEquipped, "Cargo placed on the ground.", droppedAt: dropCell);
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

        private void CompleteInventoryChange(HashSet<string> previouslyEquipped, string message, Vector2Int? droppedAt = null)
        {
            State.loadout.LimitHealth(State);
            EquipNewGear(previouslyEquipped);
            Message = message;
            if (droppedAt.HasValue)
                Emit(RoomCue.Box, droppedAt.Value, message);
        }

        private bool NoGroundDropSpace()
        {
            Message = GameText.Get("field.noGroundDropSpace", "There is no reachable space to leave cargo here.");
            return false;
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

            Vector2Int dropCell = State.player;
            int remainder = offer.Dropped == null && item.type == ExpeditionItemType.Material ? PickupRemainder(item) : 0;
            if (replacement.HasValue || (remainder > 0 && remainder < item.amount))
            {
                if (GroundDropCell(State.player) is not Vector2Int legal)
                    return NoGroundDropSpace();
                dropCell = legal;
            }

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
                GroundItems.Add(new GroundCargo { cell = dropCell, stack = removed, wasCarried = true });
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
                GroundItems.Add(new GroundCargo { cell = dropCell, stack = new CargoStack { kind = kind, quantity = item.amount - packed } });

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
