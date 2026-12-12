using System.IO;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Test.TestingUtility.Shared;

namespace GameWorld.Core.Test.Vfx
{
    // The game's own packs, from the data folder in WH3_DATA; the test is skipped without it.
    // Disposing it disposes the runner the packs were loaded into
    record VanillaPackSet(AssetEditorTestRunner Runner, List<IPackFileContainer> Containers) : IDisposable
    {
        public void Dispose() => Runner.Dispose();
    }

    static class VanillaPacks
    {
        public static VanillaPackSet Load(params string[] packNames)
        {
            var dataFolder = Environment.GetEnvironmentVariable("WH3_DATA");
            Assume.That(dataFolder != null && Directory.Exists(dataFolder), "set WH3_DATA");

            var runner = new AssetEditorTestRunner([]);
            runner.CreateCaContainer();
            var loader = (IPackFileContainerLoader)runner.ServiceProvider.GetService(typeof(IPackFileContainerLoader))!;
            var containers = packNames
                .Select(x => runner.PackFileService.AddContainer(loader.CreateFromPackFile(PackFileContainerType.Normal, Path.Combine(dataFolder!, x), true))!)
                .ToList();
            return new VanillaPackSet(runner, containers);
        }
    }
}
