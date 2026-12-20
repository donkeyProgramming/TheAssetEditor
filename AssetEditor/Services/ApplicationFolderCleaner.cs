using System.IO;
using AssetEditor.Hosting.Plugins;
using Shared.Core.Misc;
using Shared.Core.PackFiles.Utility;

namespace AssetEditor.Services
{
    /// <summary>File > Clear AssetEditor folder: deletes what AssetEditor keeps in %USERPROFILE%\AssetEditor (settings,
    /// logs, caches, schemas), but not the plugins the user installed there, nor the saved plugin list, nor the folders
    /// of packs being edited.</summary>
    public static class ApplicationFolderCleaner
    {
        // The folder plugins are installed into, DirectoryHelper.PluginsDirectory
        public static string PluginsFolderName => Path.GetFileName(DirectoryHelper.PluginsDirectory);

        // The folder the caches are in, DirectoryHelper.CacheDirectory. The plugin list in it says what not to load.
        public static string CacheFolderName => Path.GetFileName(DirectoryHelper.CacheDirectory);

        /// <summary>Deletes everything in <paramref name="applicationDirectory"/> except the Plugins folder and the plugin
        /// list in the Cache folder. Anything that can't be deleted, such as the log file AssetEditor is writing to, is
        /// left and the rest still goes.</summary>
        /// <returns>The paths that couldn't be deleted.</returns>
        public static IReadOnlyList<string> Clear(string applicationDirectory)
        {
            var notDeleted = new List<string>();
            if (Directory.Exists(applicationDirectory) == false)
                return notDeleted;

            foreach (var directory in Directory.EnumerateDirectories(applicationDirectory))
            {
                var name = Path.GetFileName(directory);
                if (string.Equals(name, PluginsFolderName, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.Equals(name, CacheFolderName, StringComparison.OrdinalIgnoreCase))
                {
                    notDeleted.AddRange(ClearCache(directory));
                    continue;
                }
                DeleteFolder(directory, notDeleted);
            }

            foreach (var file in Directory.EnumerateFiles(applicationDirectory))
                TryDelete(file, () => File.Delete(file), notDeleted);

            return notDeleted;
        }

        /// <summary>Deletes the caches, for an update. They are built again when needed, so one that is in use, as the
        /// audio cache is while it's built after startup, is left and mustn't stop the update. Also keeps the plugin list,
        /// which tells the next start what not to load.</summary>
        /// <returns>The paths that couldn't be deleted.</returns>
        public static IReadOnlyList<string> ClearCache(string cacheDirectory) =>
            ClearFolder(cacheDirectory, keepFile: Path.GetFileName(PluginListService.DefaultCacheFile));

        /// <summary>Deletes what is in the folder, but not the folder, nor the file named <paramref name="keepFile"/> in
        /// it. What is in use is left and the rest still goes.</summary>
        /// <returns>The paths that couldn't be deleted.</returns>
        public static IReadOnlyList<string> ClearFolder(string folder, string? keepFile = null)
        {
            var notDeleted = new List<string>();
            if (Directory.Exists(folder) == false)
                return notDeleted;

            foreach (var directory in Directory.EnumerateDirectories(folder))
                DeleteFolder(directory, notDeleted);

            foreach (var file in Directory.EnumerateFiles(folder))
            {
                if (string.Equals(Path.GetFileName(file), keepFile, StringComparison.OrdinalIgnoreCase) == false)
                    TryDelete(file, () => File.Delete(file), notDeleted);
            }

            return notDeleted;
        }

        /// <summary>The size of the files in the folder and its subfolders, or 0 if it doesn't exist. Files that can't be
        /// read are left out.</summary>
        public static long FolderSize(string folder)
        {
            if (Directory.Exists(folder) == false)
                return 0;

            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            return new DirectoryInfo(folder).EnumerateFiles("*", options).Sum(x => x.Length);
        }

        // Deletes the folder and what is in it, except the folder of a pack being edited, which is in use until the pack is closed
        static void DeleteFolder(string folder, List<string> notDeleted)
        {
            if (PackEditingFolder.HasFolderInUse(folder) == false)
            {
                PackEditingFolder.DeleteUnusedRecords(folder);
                TryDelete(folder, () => Directory.Delete(folder, true), notDeleted);
                return;
            }
            if (PackEditingFolder.IsInUse(folder))
                return;

            // A link to a folder elsewhere is removed, not what is in the folder it links to
            if (File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))
            {
                TryDelete(folder, () => Directory.Delete(folder), notDeleted);
                return;
            }

            foreach (var directory in Directory.EnumerateDirectories(folder))
                DeleteFolder(directory, notDeleted);
            foreach (var file in Directory.EnumerateFiles(folder))
                TryDelete(file, () => File.Delete(file), notDeleted);

            if (Directory.EnumerateFileSystemEntries(folder).Any() == false)
                TryDelete(folder, () => Directory.Delete(folder), notDeleted);
        }

        static void TryDelete(string path, Action delete, List<string> notDeleted)
        {
            try
            {
                delete();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                notDeleted.Add(path);
            }
        }
    }
}
