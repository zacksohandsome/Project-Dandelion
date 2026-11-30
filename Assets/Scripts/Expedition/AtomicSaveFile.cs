using System;
using System.IO;
using System.Text;

namespace Dandelion.Expedition
{
    public static class AtomicSaveFile
    {
        public static bool TryWrite(string current, string backup, string lease, string content,
            bool checkPrevious = false, string expectedPrevious = null)
        {
            string pending = current + $".pending-{Guid.NewGuid():N}";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(current));
                using var writeLease = new FileStream(lease, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
                bool hasCurrent = File.Exists(current);
                if (checkPrevious && (hasCurrent ? File.ReadAllText(current) : null) != expectedPrevious)
                    return false;
                using (var output = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] payload = Encoding.UTF8.GetBytes(content);
                    output.Write(payload, 0, payload.Length);
                    output.Flush(true);
                }

                if (hasCurrent)
                    File.Replace(pending, current, backup);
                else
                    File.Move(pending, current);
                return true;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                try
                {
                    File.Delete(pending);
                }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                {
                    // A temporary file is never considered a completed save.
                }
                return false;
            }
        }
    }
}
