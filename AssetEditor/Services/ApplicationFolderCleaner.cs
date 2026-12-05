using System.IO;
using Shared.Core.Misc;

namespace AssetEditor.Services
{
    /// <summary>File > Clear AssetEditor folder: deletes what AssetEditor keeps in %USERPROFILE%\AssetEditor (settings,
    /// logs, caches, schemas), but not the plugins the user installed there.</summary>
    public static class ApplicationFolderCleaner
    {
        // The folder plugins are installed into, DirectoryHelper.PluginsDirectory
        public static string PluginsFolderName => Path.GetFileName(DirectoryHelper.PluginsDirectory);

        /// <summary>Deletes everything in <paramref name="applicationDirectory"/> except the Plugins folder. Anything
        /// that can't be deleted, such as the log file AssetEditor is writing to, is left and the rest still goes.</summary>
        /// <returns>The paths that couldn't be deleted.</returns>
        public static IReadOnlyList<string> Clear(string applicationDirectory)
        {
            var notDeleted = new List<string>();
            if (Directory.Exists(applicationDirectory) == false)
                return notDeleted;

            foreach (var directory in Directory.EnumerateDirectories(applicationDirectory))
            {
                if (string.Equals(Path.GetFileName(directory), PluginsFolderName, StringComparison.OrdinalIgnoreCase))
                    continue;
                TryDelete(directory, () => Directory.Delete(directory, true), notDeleted);
            }

            foreach (var file in Directory.EnumerateFiles(applicationDirectory))
                TryDelete(file, () => File.Delete(file), notDeleted);

            return notDeleted;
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
