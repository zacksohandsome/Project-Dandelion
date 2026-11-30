using System;
using Dandelion.Expedition;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Dandelion.Campaign
{
    internal static class CampaignFlow
    {
        internal const string TitleScene = "Title";
        internal const string DepotScene = "Depot";
        internal static CampaignStore Store { get; private set; }
        internal static OrientationVisit Orientation { get; private set; }
        internal static DispatchVisit Dispatch { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Store = CampaignStore.OpenProfile();
            Orientation = null;
            Dispatch = null;
        }

        internal static void BeginOrientation(string profile, bool review)
        {
            Orientation = new OrientationVisit(profile, review);
            SceneManager.LoadScene("EntryTest");
        }

        internal static void Depart(CampaignProgress progress, CargoDistrict district, ExpeditionDifficulty difficulty)
        {
            if (CampaignRules.DistrictRequirement(progress, district) != null)
                return;
            Dispatch = new DispatchVisit(progress.profileId, Guid.NewGuid().ToString("N"), progress.revision,
                progress.PrepareLoadout(), 0, difficulty, Environment.TickCount, district);
            SceneManager.LoadScene("ExpeditionTrial");
        }

        internal static void Continue(CampaignProgress progress)
        {
            ExpeditionState active = progress.ActiveRun();
            Dispatch = new DispatchVisit(progress.profileId, active.dispatchId, progress.revision,
                null, active.configuration, active.difficulty, active.seed, active.district);
            SceneManager.LoadScene("ExpeditionTrial");
        }

        internal static OrientationVisit TakeOrientation()
        {
            OrientationVisit visit = Orientation;
            Orientation = null;
            return visit;
        }

        internal static DispatchVisit TakeDispatch()
        {
            DispatchVisit visit = Dispatch;
            Dispatch = null;
            return visit;
        }

        internal sealed class OrientationVisit
        {
            internal readonly string ProfileId;
            internal readonly bool Review;

            internal OrientationVisit(string profileId, bool review)
            {
                ProfileId = profileId;
                Review = review;
            }
        }

        internal sealed class DispatchVisit
        {
            internal readonly string ProfileId;
            internal readonly string Id;
            internal readonly int Revision;
            internal readonly ExpeditionLoadout Loadout;
            internal readonly int Layout;
            internal readonly ExpeditionDifficulty Difficulty;
            internal readonly int Seed;
            internal readonly CargoDistrict District;

            internal DispatchVisit(string profileId, string id, int revision, ExpeditionLoadout loadout, int layout,
                ExpeditionDifficulty difficulty, int seed, CargoDistrict district)
            {
                ProfileId = profileId;
                Id = id;
                Revision = revision;
                Loadout = loadout;
                Layout = layout;
                Difficulty = difficulty;
                Seed = seed;
                District = district;
            }
        }
    }
}
