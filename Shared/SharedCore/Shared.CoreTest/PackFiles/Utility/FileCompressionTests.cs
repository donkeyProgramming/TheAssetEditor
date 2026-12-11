using Shared.Core.Games;
using Shared.TestUtility;
using System.Text;
using Moq;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;

namespace Shared.CoreTest.PackFiles.Utility
{
    internal class FileCompressionTests
    {
        private IPackFileService _packFileService;
        private IPackFileContainer _container;

        [SetUp]
        public void Setup()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            _packFileService = TestPackFileService.Create(eventHub.Object);
            _container = _packFileService.CreateNewPackFileContainer("EncryptedOutput", PackFileVersion.PFH5, PackFileCAType.MOD, true);

            // Use files that are large enough for compression to be effective as files that are too small may actually increase in size when compressed
            List<NewPackFileEntry> files = [
                new("Directory_0", PackFile.CreateFromASCII("file0.txt", new string('A', 1_024))),
                new("Directory_0", PackFile.CreateFromASCII("file1.txt", new string('B', 2_048))),
                new("Directory_0\\subfolder", PackFile.CreateFromASCII("subfile0.txt", new string('C', 4_096))),
                new("Directory_0\\subfolder", PackFile.CreateFromASCII("subfile1.txt", new string('D', 8_192)))
            ];

            _packFileService.AddFilesToPack(_container, files);
        }

        [Test]
        public void TestCompressAndDecompressPackFile()
        {
            var compressionFormats = Enum.GetValues<CompressionFormat>().Where(compressionFormat => compressionFormat != CompressionFormat.None);
            var originals = _container.GetAllFiles().ToDictionary(file => file.Value.Name, file => file.Value.DataSource.ReadData());

            foreach (var fileName in originals.Keys)
            {
                var data = originals[fileName];

                foreach (var compressionFormat in compressionFormats)
                {
                    var compressedData = FileCompression.Compress(data, compressionFormat);
                    var decompressedData = FileCompression.Decompress(compressedData, data.Length, compressionFormat);
                    Assert.That(decompressedData, Has.Length.EqualTo(data.Length), $"[{compressionFormat}] {fileName} length mismatch");

                    var expectedValue = Encoding.UTF8.GetString(originals[fileName]);
                    var actualValue = Encoding.UTF8.GetString(decompressedData);
                    Assert.That(actualValue, Is.EqualTo(expectedValue), $"[{compressionFormat}] {fileName} content mismatch after round-trip");

                    // Feed back in for the next iteration
                    data = decompressedData;
                }
            }
        }

        [TestCase("folder\\file.material", CompressionFormat.Lz4)]
        [TestCase("folder\\file.collision", CompressionFormat.Lz4)]
        [TestCase("folder\\file.xml", CompressionFormat.None)]
        [TestCase("folder\\file.XML", CompressionFormat.None)]
        [TestCase("folder\\file.wem", CompressionFormat.None)]
        [TestCase("folder\\file.anim", CompressionFormat.Zstd)]
        [TestCase("folder\\file", CompressionFormat.None)]
        [TestCase("db\\table", CompressionFormat.Zstd)]
        public void GetCompressionFormat_Warhammer3(string fileName, CompressionFormat expectedCompressionFormat)
        {
            var gameInformation = GameInformationDatabase.GetGameById(GameTypeEnum.Warhammer3);

            Assert.That(FileCompression.GetCompressionFormat(gameInformation, fileName), Is.EqualTo(expectedCompressionFormat));
        }

        [TestCase("folder\\file.bin", CompressionFormat.Lzma1)]
        [TestCase("folder\\file.dds", CompressionFormat.None)]
        [TestCase("folder\\file.rigid_model_v2", CompressionFormat.None)]
        [TestCase("folder\\file.wsmodel", CompressionFormat.None)]
        [TestCase("folder\\file.xml", CompressionFormat.None)]
        [TestCase("folder\\file", CompressionFormat.None)]
        [TestCase("db\\table", CompressionFormat.None)]
        [TestCase("text\\file.loc", CompressionFormat.None)]
        public void GetCompressionFormat_Warhammer2(string fileName, CompressionFormat expectedCompressionFormat)
        {
            var gameInformation = GameInformationDatabase.GetGameById(GameTypeEnum.Warhammer2);

            Assert.That(FileCompression.GetCompressionFormat(gameInformation, fileName), Is.EqualTo(expectedCompressionFormat));
        }

        [TestCase(GameTypeEnum.ThronesOfBritannia)]
        [TestCase(GameTypeEnum.ThreeKingdoms)]
        [TestCase(GameTypeEnum.Troy)]
        [TestCase(GameTypeEnum.Pharaoh)]
        [TestCase(GameTypeEnum.PharaohDynasties)]
        public void GetCompressionFormat_GamesWithoutCompressedFiles_IsNone(GameTypeEnum game)
        {
            var gameInformation = GameInformationDatabase.GetGameById(game);

            foreach (var fileName in new[] { "folder\\file.bin", "folder\\file.dds", "folder\\file.xml", "folder\\file", "db\\table" })
                Assert.That(FileCompression.GetCompressionFormat(gameInformation, fileName), Is.EqualTo(CompressionFormat.None), fileName);
        }
    }
}
