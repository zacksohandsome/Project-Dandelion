using System.Linq;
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
            if (state == null || !state.IsValid() || state.dispatchId != dispatchId || state.loadout == null)
                return false;
            if (store.Read(out CampaignProgress saved) != CheckpointStatus.Ready || saved.profileId != profileId)
                return false;
            if (saved.settledDispatch == dispatchId)
            {
                Settlement = saved.settlement;
                return state.result != ExpeditionResult.Exploring && !saved.HasDispatch;
            }
            string snapshot = JsonUtility.ToJson(state);
            if (snapshot == saved.activeCheckpoint)
                return true;

            ExpeditionSettlement settlement = null;
            bool applied = store.Update(profileId, progress =>
            {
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
                {
                    return false;
                }

                if (state.result != ExpeditionResult.Exploring)
                {
                    CampaignRules.Settle(progress, state);
                    settlement = progress.settlement;
                }
                else
                {
                    progress.activeCheckpoint = snapshot;
                    progress.bossUnlocked |= state.bossDefeated;
                }
                return true;
            }) == CampaignChange.Applied;
            if (applied)
                Settlement = settlement;
            return applied;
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
