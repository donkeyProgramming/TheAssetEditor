using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;

namespace Test.TestingUtility.Shared
{
    public static class InMemoryPack
    {
        /// <summary>
        /// Adds an empty pack that says it was opened from systemFilePath, without that file existing. For tests of
        /// code that treats packs opened from disk differently, such as reloading them after another program saves
        /// them, that raise the events themselves instead of writing a pack to disk.
        /// </summary>
        public static IPackFileContainer AddAsIfOpenedFrom(IPackFileService packFileService, string name, string systemFilePath)
        {
            var container = PackFileContainer.CreatePackFile(name, systemFilePath);
            Assert.That(packFileService.AddContainer(container), Is.Not.Null, $"{name} was refused");
            return container;
        }
    }
}
