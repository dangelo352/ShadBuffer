using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace ShadBuffer
{
    // Independent sidecar: settings saves cannot discard favorites, and media is never changed.
    public sealed class LibraryFavorites
    {
        private readonly string path;
        private HashSet<string> paths;
        private bool readable = true;
        public string Error { get; private set; }

        public LibraryFavorites(string path)
        {
            this.path = path;
            paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(path))
                    paths.UnionWith(new JavaScriptSerializer().Deserialize<string[]>(File.ReadAllText(path)) ?? new string[0]);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException)
            {
                readable = false;
                Error = "Favorites could not be read; existing file has been preserved.";
            }
        }

        public bool Contains(string file) { return paths.Contains(file); }

        public bool Toggle(string file)
        {
            if (!readable) return false;
            var next = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
            if (!next.Remove(file)) next.Add(file);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                File.WriteAllText(temp, new JavaScriptSerializer().Serialize(next.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray()));
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
                paths = next;
                Error = null;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Error = "Could not save favorites. Your previous favorites are unchanged.";
                return false;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    public static class LibraryQuery
    {
        // Every word must match either the filename or game folder, in any order.
        public static List<LibraryFile> Select(IEnumerable<LibraryFolder> folders, string folderName,
            string search, int days, bool favoritesOnly, Func<string, bool> favorite, bool bySize, DateTime now)
        {
            string[] terms = (search ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var matches = folders.Where(f => folderName == null || f.Name == folderName)
                .SelectMany(f => f.Files.Where(file =>
                    terms.All(term => ((file.Name ?? "") + " " + f.Name).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    && (days == 0 || file.Modified >= now.AddDays(-days))
                    && (!favoritesOnly || favorite(file.Path))));
            return (bySize ? matches.OrderByDescending(f => f.Size) : matches.OrderByDescending(f => f.Modified))
                .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static string Storage(string root)
        {
            try
            {
                if (string.IsNullOrEmpty(root)) return "Disk space unavailable";
                var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root)));
                return Library.SizeText(drive.AvailableFreeSpace) + " free on " + drive.Name;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            { return "Disk space unavailable"; }
        }
    }
}
