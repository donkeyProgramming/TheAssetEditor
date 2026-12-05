using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Settings;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    [TestFixture(typeof(CachedPackFileContainer))]
    [TestFixture(typeof(PackFileContainer))]
    [TestFixture(typeof(SystemFolderContainer))]
    internal class PackFileContainerTests_SaveToDisk : PackFileContainerTests_TestBase
    {
        public PackFileContainerTests_SaveToDisk(Type containerType) : base(containerType) { }

        string _packPath = null!;
        readonly GameInformation _gameInfo = GameInformationDatabase.GetGameById(GameTypeEnum.Warhammer3);

        [SetUp]
        public void SetUpPackPath() => _packPath = Path.Combine(Path.GetTempPath(), "SaveToDiskTest_" + Guid.NewGuid().ToString("N") + ".pack");

        [TearDown]
        public void DeletePack()
        {
            if (File.Exists(_packPath))
                File.Delete(_packPath);
        }

        // Every container type gets an expected outcome, so none of the three cases is skipped
        [Test]
        public void SaveToDisk()
        {
            if (IsCachedContainer)
            {
                // The game's own packs, cached: never written back
                Assert.Throws<InvalidOperationException>(() => _container.SaveToDisk(_packPath, false, _gameInfo));
                return;
            }

            if (!IsSystemFolderContainer)
            {
                // The test files point into c:\game\data\pack1.pack, which doesn't exist, so there is nothing to copy from
                Assert.That(() => _container.SaveToDisk(_packPath, false, _gameInfo), Throws.Exception);
                return;
            }

            _container.SaveToDisk(_packPath, false, _gameInfo);

            using var stream = File.OpenRead(_packPath);
            using var reader = new BinaryReader(stream);
            var loaded = PackFileSerializerLoader.Load(_packPath, stream.Length, reader, new CaPackDuplicateFileResolver());
            foreach (var file in TestFiles)
            {
                var saved = loaded.FindFile(file.RelativePath);
                Assert.That(saved, Is.Not.Null, file.RelativePath);
                // The base fills each file with 'X' (the saved copy may be compressed, so compare what reads back)
                Assert.That(saved!.DataSource.ReadData(), Is.EqualTo(Enumerable.Repeat((byte)'X', (int)file.Size)), file.RelativePath);
            }
        }
    }
}
