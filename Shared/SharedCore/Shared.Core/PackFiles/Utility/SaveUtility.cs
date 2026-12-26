namespace Shared.Core.PackFiles.Utility
{
    public static class SaveUtility
    {
        public static bool IsFilenameUnique(IPackFileService pfs, string path)
        {
            var activeContainer = pfs.GetActiveContainer();
            if (activeContainer == null)
                throw new Exception("Can not check if filename is unique if no out packfile is selected");

            var file = pfs.FindFile(path, pfs.GetActiveContainer());
            return file == null;
        }

        public static string EnsureEnding(string text, string ending)
        {
            text = text.ToLower();
            var hasCorrectEnding = text.EndsWith(ending);
            if (!hasCorrectEnding)
            {
                text = Path.GetFileNameWithoutExtension(text);
                text = text + ending;
            }

            return text;
        }

        // Writes path_temp, then moves it over path in one step, so path only ever holds the old
        // file or the complete new one. The temp file is removed if anything fails.
        public static T WriteThroughTempFile<T>(string path, Func<BinaryWriter, T> write)
        {
            var tempPath = path + "_temp";
            try
            {
                T result;
                using (var stream = new FileStream(tempPath, FileMode.Create))
                using (var writer = new BinaryWriter(stream))
                    result = write(writer);

                File.Move(tempPath, path, overwrite: true);
                return result;
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
        }
    }
}
