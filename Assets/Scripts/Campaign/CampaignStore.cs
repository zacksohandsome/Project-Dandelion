using System;
using System.IO;
using Dandelion.Expedition;
using UnityEngine;

namespace Dandelion.Campaign
{
    public enum CampaignChange { Applied, Unavailable, SaveFailed }

    public sealed class CampaignStore
    {
        private readonly string current;
        private readonly string previous;
        private readonly string lease;

        public CampaignStore(string folder)
        {
            current = Path.Combine(folder, "campaign.json");
            previous = Path.Combine(folder, "campaign.previous.json");
            lease = Path.Combine(folder, "campaign.lock");
        }

        public static CampaignStore OpenProfile() => new(Path.Combine(Application.persistentDataPath,
            Application.isEditor ? "editor-qa" : "player"));

        public CheckpointStatus Read(out CampaignProgress progress) => ReadFile(current, out progress, out _);

        public CheckpointStatus ReadPrevious(out CampaignProgress progress) => ReadFile(previous, out progress, out _);

        public bool RestorePrevious()
        {
            CheckpointStatus status = ReadFile(current, out _, out string original);
            if (status is not (CheckpointStatus.Unreadable or CheckpointStatus.Incompatible) || original == null ||
                ReadPrevious(out CampaignProgress backup) != CheckpointStatus.Ready)
                return false;
            string rejected = current + $".rejected-{Guid.NewGuid():N}";
            return AtomicSaveFile.TryWrite(current, rejected, lease, JsonUtility.ToJson(backup), true, original);
        }

        public CampaignChange StartNew(int seed, bool replace)
        {
            CheckpointStatus status = ReadFile(current, out _, out string original);
            if ((status != CheckpointStatus.Missing && !replace) || (status == CheckpointStatus.Unreadable && original == null))
                return CampaignChange.Unavailable;
            return Write(CampaignProgress.New(seed), original) ? CampaignChange.Applied : CampaignChange.SaveFailed;
        }

        public CampaignChange Update(string profileId, Func<CampaignProgress, bool> change)
        {
            if (ReadFile(current, out CampaignProgress progress, out string original) != CheckpointStatus.Ready)
                return CampaignChange.SaveFailed;
            if (progress.profileId != profileId || !change(progress))
                return CampaignChange.Unavailable;
            progress.revision++;
            return Write(progress, original) ? CampaignChange.Applied : CampaignChange.SaveFailed;
        }

        private bool Write(CampaignProgress progress, string original) => progress.IsValid() &&
            AtomicSaveFile.TryWrite(current, previous, lease, JsonUtility.ToJson(progress), true, original);

        private static CheckpointStatus ReadFile(string path, out CampaignProgress progress, out string original)
        {
            progress = null;
            original = null;
            try
            {
                original = File.ReadAllText(path);
                var candidate = JsonUtility.FromJson<CampaignProgress>(original);
                if (candidate == null)
                    return CheckpointStatus.Unreadable;
                if (candidate.version != 1)
                    return CheckpointStatus.Incompatible;
                if (!candidate.IsValid())
                    return CheckpointStatus.Unreadable;
                progress = candidate;
                return CheckpointStatus.Ready;
            }
            catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException)
            {
                return CheckpointStatus.Missing;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return CheckpointStatus.Unreadable;
            }
        }
    }
}
