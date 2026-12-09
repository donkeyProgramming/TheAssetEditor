using System.Text;
using System.Text.Json;
using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.TestUtility;
using Test.TestingUtility.TestUtility;

namespace Shared.CoreTest.PackFiles.Utility
{
    internal class GameSelectionTests
    {
        [TestCase(GameTypeEnum.Unknown)]
        [TestCase(GameTypeEnum.Arena)]
        [TestCase((GameTypeEnum)999)]
        public void ReadHeader_InvalidGame_ThrowsBeforeReading(GameTypeEnum game)
        {
            using var stream = new MemoryStream([1, 2, 3, 4]);
            using var reader = new BinaryReader(stream);
            Assert.Throws<InvalidOperationException>(() => PackFileSerializerLoader.ReadHeader(reader, game));
            Assert.That(stream.Position, Is.Zero);
            Assert.Throws<InvalidOperationException>(() => PackFileSerializerLoader.Load("unused.pack", stream.Length,
                reader, new CaPackDuplicateFileResolver(), game));
            Assert.That(stream.Position, Is.Zero);
        }

        [Test]
        public void ReadData_UnknownGame_ThrowsBeforeOpeningTheSource()
        {
            var parent = new PackedFileSourceParent { FilePath = "missing.pack", GameType = GameTypeEnum.Unknown };
            var source = new PackedFileSource(parent, 0, 1, false, false, CompressionFormat.None, 0);
            using var stream = new MemoryStream([1]);

            Assert.Throws<InvalidOperationException>(() => source.ReadData());
            Assert.Throws<InvalidOperationException>(() => source.ReadData(stream));
            Assert.Throws<InvalidOperationException>(() => source.PeekData(1));
            Assert.Throws<InvalidOperationException>(() => source.ReadDataWithoutDecompressing());
            Assert.That(stream.Position, Is.Zero);
        }

        [Test]
        public void Encryption_UnknownGame_ThrowsEvenForEmptyData()
        {
            Assert.Throws<InvalidOperationException>(() => FileEncryption.Encrypt([], GameTypeEnum.Unknown));
            Assert.Throws<InvalidOperationException>(() => FileEncryption.Decrypt([], GameTypeEnum.Unknown));
            Assert.Throws<InvalidOperationException>(() => FileEncryption.DecryptInPlace([], 0, GameTypeEnum.Unknown));
        }

        [Test]
        public void Save_UnknownGame_ThrowsWithoutWriting()
        {
            var container = PackFileContainer.CreatePackFile("test", GameTypeEnum.Warhammer3);
            var game = new GameInformation { Type = GameTypeEnum.Unknown, DisplayName = "Unknown", PackFileVersion = PackFileVersion.PFH5 };
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);

            Assert.Throws<InvalidOperationException>(() => PackFileSerializerWriter.SaveToByteArray("unused.pack", container, writer, game));
            Assert.That(stream.Length, Is.Zero);
            Assert.That(container.PackFileSettings.GameVersion, Is.EqualTo(GameTypeEnum.Warhammer3));
        }

        [TestCase(GameTypeEnum.Unknown)]
        [TestCase(GameTypeEnum.Arena)]
        [TestCase((GameTypeEnum)999)]
        public void CreatePack_UnsupportedGame_Throws(GameTypeEnum game)
        {
            Assert.Throws<InvalidOperationException>(() => PackFileContainer.CreatePackFile("test", game));
            Assert.Throws<InvalidOperationException>(() => PackFileContainer.CreateReadOnlyPackFile("test", game));
            Assert.Throws<InvalidOperationException>(() => PackFileContainer.CreateCaPackFile("test", game));
        }

        [TestCase(GameTypeEnum.Warhammer3, PackFileVersion.PFH5)]
        [TestCase(GameTypeEnum.Troy, PackFileVersion.PFH6)]
        [TestCase(GameTypeEnum.Attila, PackFileVersion.PFH4)]
        public void CreatePack_RecordsTheGameAndUsesItsModPackVersion(GameTypeEnum game, PackFileVersion version)
        {
            var container = PackFileContainer.CreatePackFile("test", game);

            Assert.That(container.PackFileSettings.GameVersion, Is.EqualTo(game));
            Assert.That(container.Header.Version, Is.EqualTo(version));
        }

        [Test]
        public void ValidateGame_DifferentGame_ThrowsWithoutChangingTheRecordedGame()
        {
            var settings = new PackFileSettings();
            settings.GameVersion = GameTypeEnum.Warhammer3;
            Assert.Throws<InvalidOperationException>(() => GameInformationDatabase.ValidateGame(GameInformationDatabase.GetGameById(GameTypeEnum.Warhammer2), settings.GameVersion));
            Assert.That(settings.GameVersion, Is.EqualTo(GameTypeEnum.Warhammer3));
        }

        [TestCase(GameTypeEnum.Unknown)]
        [TestCase(GameTypeEnum.Arena)]
        [TestCase((GameTypeEnum)999)]
        public void ValidateGame_UnsupportedIntendedGame_Throws(GameTypeEnum game)
        {
            var intendedGame = new GameInformation { Type = game, DisplayName = "Unsupported", PackFileVersion = PackFileVersion.PFH5 };

            Assert.Throws<InvalidOperationException>(() => GameInformationDatabase.ValidateGame(intendedGame, GameTypeEnum.Warhammer3));
        }

        [TestCase(GameTypeEnum.Unknown)]
        [TestCase(GameTypeEnum.Arena)]
        [TestCase((GameTypeEnum)999)]
        public void ValidateGame_UnsupportedRecordedGame_Throws(GameTypeEnum recordedGame)
        {
            var game = GameInformationDatabase.GetGameById(GameTypeEnum.Warhammer3);

            Assert.Throws<InvalidOperationException>(() => GameInformationDatabase.ValidateGame(game, recordedGame));
        }

        [Test]
        public void ValidateGame_MatchingGame_Succeeds()
        {
            var game = GameInformationDatabase.GetGameById(GameTypeEnum.Warhammer3);

            Assert.DoesNotThrow(() => GameInformationDatabase.ValidateGame(game, GameTypeEnum.Warhammer3));
        }

        [Test]
        public void AddContainer_DifferentGame_ThrowsWithoutLoadingIt()
        {
            var service = PackFileServiceTestHelper.Create(enforceGameFilesMustBeLoaded: false, settingsService: new ApplicationSettingsService(GameTypeEnum.Warhammer3));
            var container = PackFileContainer.CreatePackFile("test", GameTypeEnum.Warhammer2);

            Assert.Throws<InvalidOperationException>(() => service.AddContainer(container));
            Assert.That(service.GetAllPackfileContainers(), Is.Empty);
            Assert.That(container.PackFileSettings.GameVersion, Is.EqualTo(GameTypeEnum.Warhammer2));
        }

        [TestCase(GameTypeEnum.Attila, "pfh4_32_bit_keystream.pack", PackFileContainerType.Normal)]
        [TestCase(GameTypeEnum.Attila, "pfh4_32_bit_keystream.pack", PackFileContainerType.Database)]
        [TestCase(GameTypeEnum.Warhammer2, "pfh5_64_bit_keystream.pack", PackFileContainerType.Normal)]
        [TestCase(GameTypeEnum.Warhammer2, "pfh5_64_bit_keystream.pack", PackFileContainerType.Database)]
        public void AddContainer_OtherGamesFiles_KeepTheirGameAndCanBeCopiedFrom(GameTypeEnum otherGame, string fixture, PackFileContainerType type)
        {
            var directory = Path.Combine(Path.GetTempPath(), "GameSelectionTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var cache = new InMemoryPackFileContainerCacheHelper();
            try
            {
                File.Copy(PathHelper.GetDataFile("EncryptionTests/" + fixture), Path.Combine(directory, "data.pack"));
                File.WriteAllText(Path.Combine(directory, "manifest.txt"), "data.pack\t1\t1");
                var settings = new ApplicationSettingsService(GameTypeEnum.Warhammer3);
                settings.CurrentSettings.GameDirectories.Add(new(otherGame, directory));
                var dialogs = new Mock<IStandardDialogs>();
                dialogs.Setup(x => x.ShowWaitCursor()).Returns(Mock.Of<IWaitCursor>());
                var loader = new PackFileContainerLoader(settings, dialogs.Object, new LocalizationManager(), cache,
                    Mock.Of<ISystemFolderContainerFactory>());
                var gameFiles = loader.CreateFromGame(type, otherGame)!;
                if (type == PackFileContainerType.Database)
                {
                    ((IDisposable)gameFiles).Dispose();
                    gameFiles = loader.CreateFromGame(type, otherGame)!;
                }
                try
                {
                    // Only another game's packs are loaded here, which on its own would refuse the active game's project
                    var service = PackFileServiceTestHelper.Create(enforceGameFilesMustBeLoaded: false, settingsService: settings);
                    Assert.That(service.AddContainer(gameFiles), Is.SameAs(gameFiles));
                    Assert.That(gameFiles.PackFileSettings.GameVersion, Is.EqualTo(otherGame));
                    var projectPath = Path.Combine(directory, "project");
                    Directory.CreateDirectory(projectPath);
                    using var project = new SystemFolderContainer(projectPath, GameTypeEnum.Warhammer3, new FileSystemAccess());
                    Assert.That(service.AddContainer(project), Is.SameAs(project));
                    const string fileName = "i_am_encrypted.txt";
                    service.CopyFileFromOtherPackFile(gameFiles, fileName, project);
                    Assert.That(File.ReadAllText(Path.Combine(projectPath, fileName)), Is.EqualTo("I am encrypted!"));
                    Assert.That(gameFiles.FindFile(fileName)!.DataSource, Is.InstanceOf<PackedFileSource>());
                    var output = Path.Combine(directory, "output.pack");
                    service.SavePackContainer(project, output, false);
                    using var stream = File.OpenRead(output);
                    using var reader = new BinaryReader(stream);
                    var saved = PackFileSerializerLoader.Load(output, stream.Length, reader, new CaPackDuplicateFileResolver(), GameTypeEnum.Warhammer3);
                    Assert.That(Encoding.ASCII.GetString(saved.FindFile(fileName)!.DataSource.ReadData()), Is.EqualTo("I am encrypted!"));
                    Assert.That(settings.Game.Type, Is.EqualTo(GameTypeEnum.Warhammer3));
                }
                finally
                {
                    (gameFiles as IDisposable)?.Dispose();
                }
            }
            finally
            {
                cache.Dispose();
                Directory.Delete(directory, true);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AddContainer_UnknownRecordedGame_ThrowsWithoutAssigningAGame(bool isCaPackFile)
        {
            var service = PackFileServiceTestHelper.Create(enforceGameFilesMustBeLoaded: false, settingsService: new ApplicationSettingsService(GameTypeEnum.Warhammer3));
            // As a pack whose settings record no game would be
            var container = PackFileContainer.CreatePackFile("unassigned", GameTypeEnum.Warhammer3);
            container.PackFileSettings.GameVersion = GameTypeEnum.Unknown;
            container.IsCaPackFile = isCaPackFile;

            Assert.Throws<InvalidOperationException>(() => service.AddContainer(container));
            Assert.That(container.PackFileSettings.GameVersion, Is.EqualTo(GameTypeEnum.Unknown));
            Assert.That(service.GetAllPackfileContainers(), Is.Empty);
        }

        [Test]
        public void CopyFileFromOtherPackFile_DestinationForDifferentGame_Throws()
        {
            var service = PackFileServiceTestHelper.Create(settingsService: new ApplicationSettingsService(GameTypeEnum.Warhammer3));
            var source = PackFileContainer.CreatePackFile("source", GameTypeEnum.Attila);
            var destination = PackFileContainer.CreatePackFile("destination", GameTypeEnum.Warhammer2);
            Assert.Throws<InvalidOperationException>(() => service.CopyFileFromOtherPackFile(source, "unused.txt", destination));
            Assert.That(destination.GetAllFiles(), Is.Empty);
        }

        [Test]
        public void WritePack_UnknownRecordedGame_ThrowsBeforeWriting()
        {
            // As a pack whose settings record no game would be
            var container = PackFileContainer.CreatePackFile("unassigned", GameTypeEnum.Warhammer3);
            container.PackFileSettings.GameVersion = GameTypeEnum.Unknown;
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            var game = GameInformationDatabase.GetGameById(GameTypeEnum.Warhammer3);

            Assert.Throws<InvalidOperationException>(() =>
                PackFileSerializerWriter.SaveToByteArray("unused.pack", container, writer, game));
            Assert.That(stream.Length, Is.Zero);
        }

        [Test]
        public void AddContainer_UnknownActiveGame_ThrowsWithoutAssigningAGame()
        {
            var service = PackFileServiceTestHelper.Create(settingsService: new ApplicationSettingsService(GameTypeEnum.Unknown));
            var container = PackFileContainer.CreatePackFile("test", GameTypeEnum.Warhammer3);
            Assert.Throws<InvalidOperationException>(() => service.AddContainer(container));
            Assert.That(service.GetAllPackfileContainers(), Is.Empty);
            Assert.That(container.PackFileSettings.GameVersion, Is.EqualTo(GameTypeEnum.Warhammer3));
        }

        [TestCase(PackFileCAType.MOD, PackFileVersion.PFH6)]
        [TestCase(PackFileCAType.MOVIE, PackFileVersion.PFH5)]
        public void CreateNewPack_UsesTheSelectedGameAndPackType(PackFileCAType type, PackFileVersion version)
        {
            var service = PackFileServiceTestHelper.Create(settingsService: new ApplicationSettingsService(GameTypeEnum.Troy));
            var container = (PackFileContainer)service.CreateNewPackFileContainer("test", type);
            Assert.That(container.PackFileSettings.GameVersion, Is.EqualTo(GameTypeEnum.Troy));
            Assert.That(container.Header.Version, Is.EqualTo(version));
            Assert.That(container.Header.PackFileType, Is.EqualTo(type));
        }

        [Test]
        public void ChangingTheSelectedGame_RejectsEditsReloadAndSaveOfTheOpenPack()
        {
            var path = Path.Combine(Path.GetTempPath(), $"PackGame_{Guid.NewGuid():N}.pack");
            try
            {
                var settings = new ApplicationSettingsService(GameTypeEnum.Warhammer3);
                var service = PackFileServiceTestHelper.Create(enforceGameFilesMustBeLoaded: false, settingsService: settings);
                var pack = service.CreateNewPackFileContainer("test", PackFileCAType.MOD, setEditablePack: true);
                var file = PackFile.CreateFromASCII("original.txt", "original");
                service.AddFilesToPack(pack, [new NewPackFileEntry("", file)]);
                service.SavePackContainer(pack, path, createBackup: false);
                var originalBytes = File.ReadAllBytes(path);

                settings.CurrentSettings.CurrentGame = GameTypeEnum.Warhammer2;

                Assert.Throws<InvalidOperationException>(() => service.SaveFile(file, "changed"u8.ToArray()));
                Assert.Throws<InvalidOperationException>(() => service.ReloadPackContainer(pack));
                Assert.Throws<InvalidOperationException>(() => service.SavePackContainer(pack, path, createBackup: false));
                Assert.That(file.DataSource.ReadData(), Is.EqualTo("original"u8.ToArray()));
                Assert.That(File.ReadAllBytes(path), Is.EqualTo(originalBytes));
                Assert.That(pack.PackFileSettings.GameVersion, Is.EqualTo(GameTypeEnum.Warhammer3));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void UnscopedLookups_UseTheActiveGame_AndExplicitPackLookupsCanReadAnotherGame()
        {
            const string sharedPath = "shared.txt";
            var settings = new ApplicationSettingsService(GameTypeEnum.Warhammer3);
            var service = PackFileServiceTestHelper.Create(enforceGameFilesMustBeLoaded: false, settingsService: settings);
            var warhammer3File = PackFile.CreateFromASCII(sharedPath, "Warhammer 3");
            var warhammer3Pack = service.CreateNewPackFileContainer("Warhammer 3", PackFileCAType.MOD);
            service.AddFilesToPack(warhammer3Pack, [new NewPackFileEntry("", warhammer3File)]);

            settings.CurrentSettings.CurrentGame = GameTypeEnum.Warhammer2;
            var warhammer2File = PackFile.CreateFromASCII(sharedPath, "Warhammer 2");
            var warhammer2Pack = service.CreateNewPackFileContainer("Warhammer 2", PackFileCAType.MOD);
            service.AddFilesToPack(warhammer2Pack, [new NewPackFileEntry("", warhammer2File)]);

            settings.CurrentSettings.CurrentGame = GameTypeEnum.Warhammer3;

            Assert.That(service.GetAllPackfileContainers(), Is.EquivalentTo(new[] { warhammer3Pack, warhammer2Pack }));
            Assert.That(service.GetActiveGamePackFileContainers(), Is.EqualTo(new[] { warhammer3Pack }));
            Assert.That(service.FindFile(sharedPath), Is.SameAs(warhammer3File));
            Assert.That(service.FindFile(sharedPath, warhammer2Pack), Is.SameAs(warhammer2File));
            Assert.That(service.FindAllWithExtention(".txt").Select(match => match.Pack), Is.EqualTo(new[] { warhammer3File }));
            Assert.That(service.FindAllWithExtention(".txt", warhammer2Pack).Select(match => match.Pack), Is.EqualTo(new[] { warhammer2File }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OpenProject_WithoutRecordedGame_PersistsTheActiveGame(bool writeUnknownGame)
        {
            var folder = Path.Combine(Path.GetTempPath(), "ProjectGame_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var settingsPath = Path.Combine(folder, "aeproject.json");
                if (writeUnknownGame)
                    File.WriteAllText(settingsPath, JsonSerializer.Serialize(new { GameVersion = GameTypeEnum.Unknown }));

                var game = PackFileServiceTestHelper.PackGame.Type;
                using var project = new SystemFolderContainer(folder, game, new FileSystemAccess());

                Assert.That(project.PackFileSettings.GameVersion, Is.EqualTo(game));
                using var saved = JsonDocument.Parse(File.ReadAllText(settingsPath));
                Assert.That(saved.RootElement.GetProperty("GameVersion").GetString(), Is.EqualTo(game.ToString()));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void OpenProject_UnknownGame_ThrowsBeforeAccessingTheFolder()
        {
            var fileSystem = new Mock<IFileSystemAccess>();

            Assert.Throws<InvalidOperationException>(() => new SystemFolderContainer(@"c:\project", GameTypeEnum.Unknown, fileSystem.Object));
            fileSystem.VerifyNoOtherCalls();
        }

        [TestCase("Warhammer2")]
        [TestCase("NotAGame")]
        public void OpenProject_InvalidOrDifferentRecordedGame_ThrowsBeforeWritingSettings(string recordedGame)
        {
            var fileSystem = new Mock<IFileSystemAccess>();
            fileSystem.Setup(x => x.DirectoryExists(@"c:\project")).Returns(true);
            fileSystem.Setup(x => x.FileExists(@"c:\project\aeproject.json")).Returns(true);
            fileSystem.Setup(x => x.FileReadAllBytes(@"c:\project\aeproject.json"))
                .Returns(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { GameVersion = recordedGame })));

            var watcher = new Mock<IFileSystemWatcher>();
            var factory = new SystemFolderContainerFactory(fileSystem.Object, () => watcher.Object, new ApplicationSettingsService(GameTypeEnum.Warhammer3), new FailingMessageDialogs(), new LocalizationManager());

            Assert.Throws<InvalidOperationException>(() => factory.Create(@"c:\project"));
            fileSystem.Verify(x => x.FileWriteAllBytes(It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never);
            watcher.Verify(x => x.Dispose(), Times.Once);
        }
    }
}
