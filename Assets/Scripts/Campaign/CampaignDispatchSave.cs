using System.Linq;
using System.Threading.Tasks;
using Dandelion.Expedition;
using UnityEngine;

namespace Dandelion.Campaign
{
    public sealed class CampaignDispatchSave : IExpeditionSave, IExpeditionSettlementSource
    {
        private readonly CampaignStore store;
        private readonly string profileId;
        private readonly string dispatchId;
        private readonly int departureRevision;
        public ExpeditionSettlement Settlement { get; private set; }

        public CampaignDispatchSave(CampaignStore store, string profileId, string dispatchId, int departureRevision)
        {
            this.store = store;
            this.profileId = profileId;
            this.dispatchId = dispatchId;
            this.departureRevision = departureRevision;
        }

        public CheckpointStatus Read(out ExpeditionState state)
        {
            state = null;
            CheckpointStatus status = store.Read(out CampaignProgress progress);
            if (status != CheckpointStatus.Ready)
                return status;
            if (progress.profileId != profileId)
                return CheckpointStatus.Unreadable;
            state = progress.ActiveRun();
            return state == null ? CheckpointStatus.Missing :
                state.dispatchId == dispatchId ? CheckpointStatus.Ready : CheckpointStatus.Unreadable;
        }

        public CheckpointStatus ReadPrevious(out ExpeditionState state)
        {
            state = null;
            return CheckpointStatus.Missing;
        }

        public bool RestorePrevious(out ExpeditionState state)
        {
            state = null;
            return false;
        }

        public bool Save(ExpeditionState state)
        {
            if (!CanSave(state))
                return false;
            string snapshot = JsonUtility.ToJson(state);
            CheckpointStatus status = store.Read(out CampaignProgress saved);
            if (ExistingSave(status, saved, state, snapshot) is bool result)
                return result;

            ExpeditionSettlement settlement = null;
            CampaignChange change = store.Update(profileId, progress => ApplyTurn(progress, state, snapshot, out settlement));
            return CompleteSave(change, settlement);
        }

        public async Task<bool> SaveAsync(ExpeditionState state)
        {
            if (!CanSave(state))
                return false;
            string snapshot = JsonUtility.ToJson(state);
            var (status, saved) = await store.ReadAsync();
            if (ExistingSave(status, saved, state, snapshot) is bool result)
                return result;

            ExpeditionSettlement settlement = null;
            CampaignChange change = await store.UpdateAsync(profileId, progress => ApplyTurn(progress, state, snapshot, out settlement));
            return CompleteSave(change, settlement);
        }

        private bool CanSave(ExpeditionState state) =>
            state != null && state.dispatchId == dispatchId && state.loadout != null && state.IsValid();

        private bool? ExistingSave(CheckpointStatus status, CampaignProgress saved, ExpeditionState state, string snapshot)
        {
            if (status != CheckpointStatus.Ready || saved.profileId != profileId)
                return false;
            if (saved.settledDispatch == dispatchId)
            {
                Settlement = saved.settlement;
                return state.result != ExpeditionResult.Exploring && !saved.HasDispatch;
            }
            return snapshot == saved.activeCheckpoint ? true : null;
        }

        private bool ApplyTurn(CampaignProgress progress, ExpeditionState state, string snapshot, out ExpeditionSettlement settlement)
        {
            settlement = null;
            ExpeditionState active = progress.ActiveRun();
            if (!progress.orientationPassed || progress.settledDispatch == dispatchId)
                return false;

            if (active == null)
            {
                if (state.turn != 0 || state.result != ExpeditionResult.Exploring || progress.revision != departureRevision ||
                    CampaignRules.DistrictRequirement(progress, state.district) != null)
                    return false;
                progress.dispatchedGear = state.loadout.AllGear().Select(gear => gear.id).ToList();
                progress.ClearCarriedSupplies();
            }
            else if (active.dispatchId != dispatchId || state.turn != active.turn + 1 || state.district != active.district ||
                state.seed != active.seed || state.configuration != active.configuration || state.layoutRevision != active.layoutRevision ||
                state.mechanismsRevision != active.mechanismsRevision || state.researchFormula != active.researchFormula)
                return false;

            progress.collection.RegisterTurn(state);
            if (state.result != ExpeditionResult.Exploring)
            {
                CampaignRules.Settle(progress, state);
                progress.collection.RegisterInventory(progress);
                settlement = progress.settlement;
            }
            else
            {
                progress.activeCheckpoint = snapshot;
                progress.bossUnlocked |= state.bossDefeated;
            }
            return true;
        }

        private bool CompleteSave(CampaignChange change, ExpeditionSettlement settlement)
        {
            if (change != CampaignChange.Applied)
                return false;
            Settlement = settlement;
            return true;
        }

        public static bool Abandon(CampaignProgress progress)
        {
            ExpeditionState active = progress.ActiveRun();
            if (active == null)
                return false;
            active.result = ExpeditionResult.Defeated;
            active.health = 0;
            CampaignRules.Settle(progress, active);
            return true;
        }
    }
}
