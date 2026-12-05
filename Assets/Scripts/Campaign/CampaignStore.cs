using System;
using System.IO;
using System.Threading.Tasks;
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
            CampaignProgress progress = CampaignProgress.New(seed);
            progress.collection = CampaignCollection.Recover(progress);
            return Write(progress, original) ? CampaignChange.Applied : CampaignChange.SaveFailed;
        }

        public CampaignChange Update(string profileId, Func<CampaignProgress, bool> change)
        {
            if (ReadFile(current, out CampaignProgress progress, out string original) != CheckpointStatus.Ready)
                return CampaignChange.SaveFailed;
            if (progress.profileId != profileId || !change(progress))
                return CampaignChange.Unavailable;
            progress.collection.RegisterInventory(progress);
            progress.revision++;
            return Write(progress, original) ? CampaignChange.Applied : CampaignChange.SaveFailed;
        }

        // 反序列化和驗證留在 Unity 執行緒，只在背景工作讀寫實體檔案。
        internal async Task<(CheckpointStatus Status, CampaignProgress Progress)> ReadAsync()
        {
            var (status, original) = await Task.Run(() => ReadContent(current));
            CampaignProgress progress = null;
            if (status == CheckpointStatus.Ready)
                status = Parse(original, out progress);
            return (status, progress);
        }

        internal async Task<CampaignChange> UpdateAsync(string profileId, Func<CampaignProgress, bool> change)
        {
            var (status, original) = await Task.Run(() => ReadContent(current));
            if (status != CheckpointStatus.Ready || Parse(original, out CampaignProgress progress) != CheckpointStatus.Ready)
                return CampaignChange.SaveFailed;
            if (progress.profileId != profileId || !change(progress))
                return CampaignChange.Unavailable;
            progress.revision++;
            if (!progress.IsValid())
                return CampaignChange.SaveFailed;
            string snapshot = JsonUtility.ToJson(progress);
            bool written = await Task.Run(() => AtomicSaveFile.TryWrite(current, previous, lease, snapshot, true, original));
            return written ? CampaignChange.Applied : CampaignChange.SaveFailed;
        }

        private bool Write(CampaignProgress progress, string original) => progress.IsValid() &&
            AtomicSaveFile.TryWrite(current, previous, lease, JsonUtility.ToJson(progress), true, original);

        private static CheckpointStatus ReadFile(string path, out CampaignProgress progress, out string original)
        {
            progress = null;
            var read = ReadContent(path);
            original = read.Content;
            return read.Status == CheckpointStatus.Ready ? Parse(original, out progress) : read.Status;
        }

        private static (CheckpointStatus Status, string Content) ReadContent(string path)
        {
            try
            {
                return (CheckpointStatus.Ready, File.ReadAllText(path));
            }
            catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException)
            {
                return (CheckpointStatus.Missing, null);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return (CheckpointStatus.Unreadable, null);
            }
        }

        private static CheckpointStatus Parse(string original, out CampaignProgress progress)
        {
            progress = null;
            try
            {
                var candidate = JsonUtility.FromJson<CampaignProgress>(original);
                if (candidate == null)
                    return CheckpointStatus.Unreadable;
                if (candidate.version != 1)
                    return CheckpointStatus.Incompatible;
                if (!candidate.IsValid())
                    return CheckpointStatus.Unreadable;
                candidate.collection ??= CampaignCollection.Recover(candidate);
                progress = candidate;
                return CheckpointStatus.Ready;
            }
            catch (ArgumentException)
            {
                return CheckpointStatus.Unreadable;
            }
        }
    }
}
