using System;
using System.Collections.Generic;
using Dandelion.Expedition;

namespace Dandelion.Campaign
{
    [Serializable]
    public sealed class CampaignCollection
    {
        public ulong gear;
        public ulong cargo;
        public ulong formulas;
        public ulong enemies;
        public List<int> gearIds = new();
        public List<int> cargoIds = new();
        public List<int> enemyIds = new();

        public bool Has(ExpeditionItemChange item) => item.type switch
        {
            ExpeditionItemType.Gear => CatalogDiscovery.Contains(item.itemId, gear, gearIds),
            ExpeditionItemType.Material => CatalogDiscovery.Contains(item.itemId, cargo, cargoIds),
            ExpeditionItemType.Formula => CatalogDiscovery.Contains(item.itemId, formulas, null),
            _ => false
        };

        public bool Has(EnemyKind kind) => CatalogDiscovery.Contains((int)kind, enemies, enemyIds);

        private void Register(ExpeditionItemChange item)
        {
            switch (item.type)
            {
                case ExpeditionItemType.Gear: CatalogDiscovery.Add(item.itemId, ref gear, ref gearIds); break;
                case ExpeditionItemType.Material: CatalogDiscovery.Add(item.itemId, ref cargo, ref cargoIds); break;
                case ExpeditionItemType.Formula: formulas |= 1UL << item.itemId; break;
            }
        }

        public void RegisterInventory(CampaignProgress progress)
        {
            foreach (Gear item in progress.warehouse)
                Register(new ExpeditionItemChange(item.kind));
            foreach (CargoKind kind in ItemCatalog.Current.CargoKinds)
                if (!CargoStack.IsCounterfeit(kind) && CampaignProgress.IsMaterial(kind) && progress.MaterialQuantity(kind) > 0)
                    Register(new ExpeditionItemChange(kind, 1));
            foreach (CargoStack stack in progress.StoredSupplies)
                RegisterStack(stack);
            foreach (CargoStack stack in progress.PackedSupplies)
                RegisterStack(stack);
            RegisterStack(progress.nextRetainedSupply);
            RegisterStack(progress.nextTrapPocket);
            RegisterStack(progress.nextSupplyPocket);
        }

        private void RegisterDefeats(ExpeditionState state)
        {
            enemies |= state.defeatedKinds;
            if (state.defeatedEnemyIds != null)
                foreach (int id in state.defeatedEnemyIds)
                    CatalogDiscovery.Add(id, ref enemies, ref enemyIds);
        }

        private void RegisterStack(CargoStack stack)
        {
            if (stack != null && !CargoStack.IsCounterfeit(stack.kind))
                Register(stack.gear != null ? new ExpeditionItemChange(stack.gear.kind) : new ExpeditionItemChange(stack.kind, 1));
        }

        private void RegisterItemEvent(ExpeditionItemChange item)
        {
            // 一般品項拾取時登錄。仿冒品只在成功消耗的回合寫入圖鑑。
            bool counterfeit = item.type == ExpeditionItemType.Material && CargoStack.IsCounterfeit((CargoKind)item.itemId);
            if (counterfeit ? item.amount < 0 : item.amount > 0)
                Register(item);
        }

        // 出勤寫檔成功時，收藏與回合進度一併寫入。裝備或試用品之後消耗、丟棄或回收都不移除收藏。
        internal void RegisterTurn(ExpeditionState state)
        {
            RegisterDefeats(state);
            if (state.recentEvents == null)
                return;
            for (int index = state.recentEvents.Count - 1; index >= 0; index--)
            {
                ExpeditionEvent entry = state.recentEvents[index];
                if (entry.turn != state.turn)
                    break;
                RegisterItemEvent(entry.item);
            }
        }

        internal static CampaignCollection Recover(CampaignProgress progress)
        {
            var collection = new CampaignCollection();
            collection.RegisterInventory(progress);
            if (progress.evacuatedWithBossTool)
                collection.enemies |= 1UL << (int)EnemyKind.GiantShawarma;
            if (progress.settlement != null && progress.settlement.hasRecoveredSample)
                collection.Register(new ExpeditionItemChange(progress.settlement.recoveredSample, 1));
            ExpeditionState active = progress.ActiveRun();
            if (active == null)
                return collection;

            collection.RegisterDefeats(active);
            foreach (FloorProgress floor in active.floors)
                foreach (EnemyProgress enemy in floor.enemies)
                    if (enemy.health == 0 && enemy.lootTaken)
                        CatalogDiscovery.Add((int)enemy.kind, ref collection.enemies, ref collection.enemyIds);
            foreach (ExpeditionEvent entry in active.recentEvents ?? new List<ExpeditionEvent>())
            {
                collection.RegisterItemEvent(entry.item);
                // 舊版停用的敵人也會是零生命。只有留有該位置受擊紀錄的才補登。
                if (entry.phrase.kind != JournalPhraseKind.Hit || entry.phrase.target.kind != JournalSubjectKind.Enemy ||
                    entry.damage <= 0 || entry.floor < 0 || entry.floor >= active.floors.Count)
                    continue;
                EnemyProgress defeated = active.floors[entry.floor].enemies.Find(enemy =>
                    enemy.placement == entry.actorIndex && (int)enemy.kind == entry.phrase.target.id && enemy.health == 0);
                if (defeated != null)
                    CatalogDiscovery.Add((int)defeated.kind, ref collection.enemies, ref collection.enemyIds);
            }
            foreach (Gear item in active.loadout.AllGear())
                collection.Register(new ExpeditionItemChange(item.kind));
            foreach (CargoStack stack in active.loadout.pack)
                collection.RegisterStack(stack);
            collection.RegisterStack(active.loadout.retained);
            collection.RegisterStack(active.loadout.trapPocket);
            collection.RegisterStack(active.loadout.supplyPocket);
            if (active.sampleClaimed || active.hasTrialDrink)
                collection.Register(new ExpeditionItemChange(active.researchFormula, 1));
            return collection;
        }
    }
}
