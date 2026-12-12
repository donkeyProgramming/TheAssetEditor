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

        /// <summary>The path a file of that type is saved to: unchanged if it already ends with the extension, which
        /// can have more than one part (".anm.meta"), and otherwise with its own extension replaced.</summary>
        public static string WithExtension(string path, string extension)
        {
            return path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? path : Path.ChangeExtension(path, extension);
        }
    }
}
