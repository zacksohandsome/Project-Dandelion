using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum CheckpointStatus { Missing, Ready, Unreadable, Incompatible }

    public interface IExpeditionSave
    {
        CheckpointStatus Read(out ExpeditionState state);
        CheckpointStatus ReadPrevious(out ExpeditionState state);
        bool Save(ExpeditionState state);
        Task<bool> SaveAsync(ExpeditionState state);
        bool RestorePrevious(out ExpeditionState state);
    }

    public sealed class ExpeditionCheckpoint : IExpeditionSave
    {
        private readonly string folder;
        private readonly string current;
        private readonly string previous;
        private readonly string lease;

        public ExpeditionCheckpoint(string folder)
        {
            this.folder = folder;
            current = Path.Combine(folder, "expedition.json");
            previous = Path.Combine(folder, "expedition.previous.json");
            lease = Path.Combine(folder, "expedition.lock");
        }

        public static ExpeditionCheckpoint OpenProfile()
        {
            string profile = Application.isEditor ? "editor-qa" : "player";
            return new ExpeditionCheckpoint(Path.Combine(Application.persistentDataPath, profile));
        }

        public CheckpointStatus Read(out ExpeditionState state) => ReadFile(current, out state);

        public CheckpointStatus ReadPrevious(out ExpeditionState state) => ReadFile(previous, out state);

        public bool Save(ExpeditionState state) => Write(state, false);

        public Task<bool> SaveAsync(ExpeditionState state)
        {
            if (state == null || !state.IsValid())
                return Task.FromResult(false);
            string snapshot = JsonUtility.ToJson(state);
            return Task.Run(() => AtomicSaveFile.TryWrite(current, previous, lease, snapshot));
        }

        public bool RestorePrevious(out ExpeditionState state)
        {
            state = null;
            if (ReadPrevious(out ExpeditionState candidate) != CheckpointStatus.Ready || !Write(candidate, true))
                return false;
            state = candidate;
            return true;
        }

        private bool Write(ExpeditionState state, bool restoring)
        {
            if (state == null || !state.IsValid())
                return false;

            string retained = restoring ? Path.Combine(folder, $"expedition.rejected-{Guid.NewGuid():N}.json") : previous;
            return AtomicSaveFile.TryWrite(current, retained, lease, JsonUtility.ToJson(state));
        }

        private static CheckpointStatus ReadFile(string path, out ExpeditionState state)
        {
            state = null;
            try
            {
                string content = File.ReadAllText(path);
                var header = JsonUtility.FromJson<VersionHeader>(content);
                if (header == null || header.version == 0)
                    return CheckpointStatus.Unreadable;
                if (header.version < 1 || header.version > ExpeditionState.CurrentVersion)
                    return CheckpointStatus.Incompatible;

                ExpeditionState candidate = JsonUtility.FromJson<ExpeditionState>(content);
                if (candidate != null)
                    candidate.version = ExpeditionState.CurrentVersion;
                if (candidate == null || !candidate.IsValid(allowRebalancedHealth: true))
                    return CheckpointStatus.Unreadable;
                candidate.loadout?.LimitHealth(candidate);
                state = candidate;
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

        [Serializable]
        private sealed class VersionHeader
        {
            public int version = 0;
        }
    }
}
