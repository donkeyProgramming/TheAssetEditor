using Shared.Core.Games;
using Shared.Core.PackFiles.Models.Containers;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    // Open tabs are found by comparing files by reference
    internal class CachedPackFileContainerTests_FileIdentity
    {
        [Test]
        public void EveryLookupOfAFileInUse_ReturnsTheSameObject()
        {
            using var container = CachedPackFileContainer.CreateFromFileList(
                "TestCache", PackFileContainerTests_TestBase.TestFiles, useInMemoryDb: true, dbFilePath: "",
                systemFilePath: @"c:\game\data", sourcePackFilePath: @"c:\game\data\pack1.pack", gameVersion: GameTypeEnum.Warhammer3);
            var path = PackFileContainerTests_TestBase.TestFiles[0].RelativePath;

            var file = container.FindFile(path)!;

            Assert.That(container.FindFile(path.ToUpper()), Is.SameAs(file));
            Assert.That(container.SearchFiles(null, null).Single(x => x.File.Name == file.Name && x.Path == path.ToLower()).File, Is.SameAs(file));
            Assert.That(container.GetAllFiles()[path.ToLower()], Is.SameAs(file));
        }
    }
}
