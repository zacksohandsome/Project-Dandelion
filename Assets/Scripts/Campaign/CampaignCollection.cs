using System;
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

        public bool Has(ExpeditionItemChange item) => ((item.type switch
        {
            ExpeditionItemType.Gear => gear,
            ExpeditionItemType.Material => cargo,
            ExpeditionItemType.Formula => formulas,
            _ => 0UL
        }) & (1UL << item.itemId)) != 0;

        public bool Has(EnemyKind kind) => (enemies & (1UL << (int)kind)) != 0;

        private void Register(ExpeditionItemChange item)
        {
            ulong bit = 1UL << item.itemId;
            switch (item.type)
            {
                case ExpeditionItemType.Gear: gear |= bit; break;
                case ExpeditionItemType.Material: cargo |= bit; break;
                case ExpeditionItemType.Formula: formulas |= bit; break;
            }
        }

        public void RegisterInventory(CampaignProgress progress)
        {
            foreach (Gear item in progress.warehouse)
                Register(new ExpeditionItemChange(item.kind));
            foreach (CargoKind kind in ItemKinds)
                if (CampaignProgress.IsMaterial(kind) && progress.MaterialQuantity(kind) > 0)
                    Register(new ExpeditionItemChange(kind, 1));
            foreach (CargoStack stack in progress.StoredSupplies)
                RegisterStack(stack);
            foreach (CargoStack stack in progress.PackedSupplies)
                RegisterStack(stack);
            RegisterStack(progress.nextRetainedSupply);
            RegisterStack(progress.nextTrapPocket);
            RegisterStack(progress.nextSupplyPocket);
        }

        private static readonly CargoKind[] ItemKinds = (CargoKind[])Enum.GetValues(typeof(CargoKind));

        private void RegisterStack(CargoStack stack)
        {
            if (stack != null)
                Register(stack.gear != null ? new ExpeditionItemChange(stack.gear.kind) : new ExpeditionItemChange(stack.kind, 1));
        }

        // 出勤寫檔成功時，收藏與回合進度一併寫入。裝備或試用品之後消耗、丟棄或回收都不移除收藏。
        internal void RegisterTurn(ExpeditionState state)
        {
            enemies |= state.defeatedKinds;
            if (state.recentEvents == null)
                return;
            for (int index = state.recentEvents.Count - 1; index >= 0; index--)
            {
                ExpeditionEvent entry = state.recentEvents[index];
                if (entry.turn != state.turn)
                    break;
                if (entry.item.amount > 0)
                    Register(entry.item);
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

            collection.enemies |= active.defeatedKinds;
            foreach (FloorProgress floor in active.floors)
                foreach (EnemyProgress enemy in floor.enemies)
                    if (enemy.health == 0 && enemy.lootTaken)
                        collection.enemies |= 1UL << (int)enemy.kind;
            foreach (ExpeditionEvent entry in active.recentEvents ?? new System.Collections.Generic.List<ExpeditionEvent>())
            {
                if (entry.item.amount > 0)
                    collection.Register(entry.item);
                // 舊版停用的敵人也會是零生命。只有留有該位置受擊紀錄的才補登。
                if (entry.phrase.kind != JournalPhraseKind.Hit || entry.phrase.target.kind != JournalSubjectKind.Enemy ||
                    entry.damage <= 0 || entry.floor < 0 || entry.floor >= active.floors.Count)
                    continue;
                EnemyProgress defeated = active.floors[entry.floor].enemies.Find(enemy =>
                    enemy.placement == entry.actorIndex && (int)enemy.kind == entry.phrase.target.id && enemy.health == 0);
                if (defeated != null)
                    collection.enemies |= 1UL << (int)defeated.kind;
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
