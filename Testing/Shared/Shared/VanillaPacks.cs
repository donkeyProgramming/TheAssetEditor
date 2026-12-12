using System.IO;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;

namespace Test.TestingUtility.Shared
{
    // Vanilla WH3 packs from WH3_DATA, read once per test run and shared by every runner that asks for them. Reading a
    // big pack's index takes seconds, and the containers are opened read-only, so tests can't change what the next one
    // sees. Tests skip when WH3_DATA isn't set. A pack that fails to load isn't cached, so the next test tries again
    // and reports its own error instead of a stale one
    public static class VanillaPacks
    {
        static readonly object s_lock = new();
        static readonly Dictionary<string, IPackFileContainer> s_packs = new(StringComparer.OrdinalIgnoreCase);

        public static string DataFolder
        {
            get
            {
                var dataFolder = Environment.GetEnvironmentVariable("WH3_DATA");
                Assume.That(dataFolder != null && Directory.Exists(dataFolder), "set WH3_DATA");
                return dataFolder!;
            }
        }

        /// <summary>Adds the named packs from WH3_DATA to the runner's pack file service.</summary>
        public static void AddTo(AssetEditorTestRunner runner, params string[] packNames)
        {
            var dataFolder = DataFolder;
            var loader = (IPackFileContainerLoader)runner.ServiceProvider.GetService(typeof(IPackFileContainerLoader))!;
            foreach (var packName in packNames)
            {
                IPackFileContainer pack;
                lock (s_lock)
                {
                    if (s_packs.TryGetValue(packName, out pack!) == false)
                        s_packs[packName] = pack = loader.CreateFromPackFile(PackFileContainerType.Normal, Path.Combine(dataFolder, packName), true);
                }
                Assert.That(runner.PackFileService.AddContainer(pack), Is.Not.Null, $"{packName} was refused");
            }
        }
    }
}
