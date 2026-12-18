namespace Shared.Core.PackFiles.Utility
{
    public static class PathNormalization
    {
        public static string NormalizeFileName(string path)
        {
            return path.Replace('/', '\\').ToLower().Trim();
        }

        public static string NormalizeDirectoryPath(string? directoryPath)
        {
            if (string.IsNullOrWhiteSpace(directoryPath))
                return string.Empty;

            return directoryPath.Replace('/', '\\').Trim().Trim('\\');
        }

        /// <summary>Whether a file of a pack ends up inside <paramref name="folder"/> when it is written there. A pack can
        /// hold any path, so one with ".." folders in it, or a full path, can lead somewhere else on the disk.</summary>
        public static bool IsInsideFolder(string folder, string relativePath)
        {
            var fullFolder = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            return Path.GetFullPath(Path.Combine(fullFolder, relativePath)).StartsWith(fullFolder, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The path a file of that type is saved to: unchanged if it already ends with the extension, which
        /// can have more than one part (".anm.meta"), and otherwise with its own extension replaced.</summary>
        public static string WithExtension(string path, string extension)
        {
            return path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? path : Path.ChangeExtension(path, extension);
        }
    }
}
