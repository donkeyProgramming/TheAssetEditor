using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Settings;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    internal class CachedPackFileContainerTests_PackFileSettings
    {
        [Test]
        public void CreateFromFileList_FileBackedCache_UsesDbPathAsSaveLocationAndPreservesGameVersion()
        {
            var dbFilePath = Path.Combine(Path.GetTempPath(), "CachedPackFileContainerTests_" + Guid.NewGuid().ToString("N") + ".db");

            try
            {
                using var container = CachedPackFileContainer.CreateFromFileList(
                    "TestCache",
                    PackFileContainerTests_TestBase.TestFiles,
                    useInMemoryDb: false,
                    dbFilePath: dbFilePath,
                    systemFilePath: @"c:\game\data",
                    sourcePackFilePath: @"c:\game\data\pack1.pack",
                    gameVersion: PackFileServiceTestHelper.PackGame.Type);

                Assert.That(container.PackFileSettings.SaveLocationPath, Is.EqualTo(dbFilePath));
                Assert.That(container.PackFileSettings.GameVersion, Is.EqualTo(PackFileServiceTestHelper.PackGame.Type));
            }
            finally
            {
                if (File.Exists(dbFilePath))
                    File.Delete(dbFilePath);
            }
        }

        [Test]
        public void GetAllFiles_ReturnsSourcesWhoseParentCarriesTheContainersGameVersion()
        {
            using var container = CachedPackFileContainer.CreateFromFileList(
                "TestCache",
                PackFileContainerTests_TestBase.TestFiles,
                useInMemoryDb: true,
                sourcePackFilePath: @"c:\game\data\pack1.pack",
                gameVersion: GameTypeEnum.Warhammer);

            var files = container.GetAllFiles();

            Assert.That(files, Is.Not.Empty);
            Assert.That(files.Values, Has.All.Matches<PackFile>(
                file => file.DataSource is PackedFileSource source && source.Parent.GameType == GameTypeEnum.Warhammer));
        }
    }
}
