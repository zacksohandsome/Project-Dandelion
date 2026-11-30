using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Dandelion.Expedition
{
    public enum CheckpointStatus { Missing, Ready, Unreadable, Incompatible }

    public sealed class ExpeditionCheckpoint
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

            string pending = Path.Combine(folder, $"expedition.pending-{Guid.NewGuid():N}.json");
            try
            {
                Directory.CreateDirectory(folder);
                using var writeLease = new FileStream(lease, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
                using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(state));
                    output.Write(json, 0, json.Length);
                    output.Flush(true);
                }

                if (File.Exists(current))
                {
                    string retained = restoring
                        ? Path.Combine(folder, $"expedition.rejected-{Guid.NewGuid():N}.json")
                        : previous;
                    File.Replace(pending, current, retained);
                }
                else
                {
                    File.Move(pending, current);
                }
                return true;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                TryDelete(pending);
                return false;
            }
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
                if (header.version != 1 && header.version != ExpeditionState.CurrentVersion)
                    return CheckpointStatus.Incompatible;

                ExpeditionState candidate = JsonUtility.FromJson<ExpeditionState>(content);
                if (candidate is { version: 1 })
                    candidate.version = ExpeditionState.CurrentVersion;
                if (candidate == null || !candidate.IsValid())
                    return CheckpointStatus.Unreadable;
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

        private static void TryDelete(string pending)
        {
            try
            {
                File.Delete(pending);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // A failed temporary cleanup does not make a checkpoint eligible to load.
            }
        }

        [Serializable]
        private sealed class VersionHeader
        {
            public int version = 0;
        }
    }
}
