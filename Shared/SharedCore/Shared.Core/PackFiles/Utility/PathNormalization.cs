namespace Shared.Core.PackFiles.Utility
{
    public static class PathNormalization
    {
        private static readonly string[] s_reservedNames = ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(x => new[] { "COM" + x, "LPT" + x })];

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

        /// <summary>Whether a file written to the path in <paramref name="folder"/> is stored at exactly that path. Windows
        /// resolves ".." folders, leaves out a dot or space at the end of a name, and takes a ":" for a hidden part of a file.</summary>
        public static bool IsStoredAsWritten(string folder, string relativePath)
        {
            if (relativePath.Split('\\').Any(x => x.IndexOfAny(Path.GetInvalidFileNameChars()) != -1))
                return false;

            var path = Path.GetFullPath(folder).TrimEnd('\\') + "\\" + relativePath;
            return string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Whether Windows can store a file or folder under the name, without changing it.</summary>
        public static bool IsValidName(string name) =>
            string.IsNullOrWhiteSpace(name) == false
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) == -1
            && name.EndsWith('.') == false
            && s_reservedNames.Contains(name.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase) == false;

        /// <summary>The path a file of that type is saved to: unchanged if it already ends with the extension, which
        /// can have more than one part (".anm.meta"), and otherwise with its own extension replaced.</summary>
        public static string WithExtension(string path, string extension)
        {
            return path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? path : Path.ChangeExtension(path, extension);
        }
    }
}
