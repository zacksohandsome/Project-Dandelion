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
        private static string returnedDispatch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Store = CampaignStore.OpenProfile();
            Orientation = null;
            Dispatch = null;
            returnedDispatch = null;
        }

        internal static void BeginOrientation(string profile, bool review)
        {
            Orientation = new OrientationVisit(profile, review);
            SceneManager.LoadScene("EntryTest");
        }

        internal static string Depart(CampaignProgress progress, CargoDistrict district, ExpeditionDifficulty difficulty)
        {
            if (!progress.orientationPassed)
                return GameText.Get("dispatch.orientationRequired", "Please pass the entry test first.");
            string requirement = CampaignRules.DistrictRequirement(progress, district);
            if (requirement != null)
                return requirement;
            int seed = Environment.TickCount;
            DistrictDefinition definition = DistrictDefinition.Load(district);
            DistrictFloorLayout[] layout = null;
            if (definition == null && CargoDistricts.IsMainline(district))
                return GameText.Get("dispatch.missingDistrict", "The district data for {0} is missing.", CargoDistricts.Name(district));
            if (definition != null && !DistrictLayout.TryGenerate(definition, seed, out layout, out string error))
                return error;
            Dispatch = new DispatchVisit(progress.profileId, Guid.NewGuid().ToString("N"), progress.revision,
                progress.PrepareLoadout(), 0, difficulty, seed, district, layout);
            SceneManager.LoadScene("ExpeditionTrial");
            return null;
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

        internal static void ReturnFromDispatch(string dispatchId)
        {
            returnedDispatch = dispatchId;
            SceneManager.LoadScene(DepotScene);
        }

        internal static string TakeReturnedDispatch()
        {
            string dispatchId = returnedDispatch;
            returnedDispatch = null;
            return dispatchId;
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
            internal readonly DistrictFloorLayout[] GeneratedLayout;

            internal DispatchVisit(string profileId, string id, int revision, ExpeditionLoadout loadout, int layout,
                ExpeditionDifficulty difficulty, int seed, CargoDistrict district, DistrictFloorLayout[] generatedLayout = null)
            {
                ProfileId = profileId;
                Id = id;
                Revision = revision;
                Loadout = loadout;
                Layout = layout;
                Difficulty = difficulty;
                Seed = seed;
                District = district;
                GeneratedLayout = generatedLayout;
            }
        }
    }
}
