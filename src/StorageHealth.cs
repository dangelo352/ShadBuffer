using System;
using System.IO;

namespace ShadBuffer
{
    public static class StorageHealth
    {
        public static long? FreeBytes(string folder)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(folder));
                var drive = new DriveInfo(root);
                return drive.IsReady ? (long?)drive.AvailableFreeSpace : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            { return null; }
        }

        public static bool IsLow(long? freeBytes, int warningGb)
        {
            return freeBytes.HasValue && freeBytes.Value < Math.Max(1, warningGb) * 1024L * 1024 * 1024;
        }
    }
}
