using Shared.Core.PackFiles.Models;
using Shared.TestUtility;

namespace Test.TestingUtility.Shared
{
    /// <summary>Packs written to disk, as another program such as RPFM writes them.</summary>
    public static class PackOnDisk
    {
        private static int s_writeCount;

        /// <summary>Writes a mod pack holding each path, with its text as the file's content. Each write gets a later write
        /// time, so a pack written twice in a row is seen to have changed.</summary>
        public static void Write(string packPath, IReadOnlyDictionary<string, string> files)
        {
            var pack = PackFileServiceTestHelper.CreatePackFile(Path.GetFileNameWithoutExtension(packPath), packPath);
            foreach (var (path, content) in files)
                pack.AddOrUpdateFile(path, PackFile.CreateFromASCII(Path.GetFileName(path), content));
            PackFileServiceTestHelper.SavePack(pack, packPath);
            File.SetLastWriteTimeUtc(packPath, DateTime.UtcNow.AddMinutes(Interlocked.Increment(ref s_writeCount)));
        }

        /// <summary>Loads the pack as opening it for editing loads it.</summary>
        public static IPackFileContainer Load(string packPath) => PackFileServiceTestHelper.LoadPack(packPath);
    }
}
