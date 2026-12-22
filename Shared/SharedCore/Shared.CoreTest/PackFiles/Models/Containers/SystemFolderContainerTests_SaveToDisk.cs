using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    [TestFixture]
    internal class SystemFolderContainerTests_SaveToDisk
    {
        private static readonly (string Path, string Content)[] CorruptionDetectionFiles =
        [
            (@"!!!packfile_corruction_detection\packfile_corruction_detection_1.txt", "This file is here to validate that the packfile has not been corrupted while saving. This is check 1"),
            (@"packfile_corruction_detection\packfile_corruction_detection_2.txt", "This file is here to validate that the packfile has not been corrupted while saving. This is check 2"),
            (@"zzzz_packfile_corruction_detection\packfile_corruction_detection_3.txt", "This file is here to validate that the packfile has not been corrupted while saving. This is check 3")
        ];

        private string _tempDir = null!;
        private string _outputDir = null!;
        private SystemFolderContainer _container = null!;
        private Mock<IFileSystemAccess> _fileSystemAccess = null!;
        private GameInformation _gameInfo = null!;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "SysFolderSave_" + Guid.NewGuid().ToString("N"));
            _outputDir = Path.Combine(Path.GetTempPath(), "SysFolderSaveOutput_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            Directory.CreateDirectory(_outputDir);

            // Create test files
            var fileA = Path.Combine(_tempDir, "folder", "fileA.txt");
            var fileB = Path.Combine(_tempDir, "fileB.bin");
            Directory.CreateDirectory(Path.GetDirectoryName(fileA)!);
            File.WriteAllText(fileA, "content A");
            File.WriteAllBytes(fileB, new byte[] { 1, 2, 3, 4, 5 });

            _fileSystemAccess = new Mock<IFileSystemAccess>();
            _fileSystemAccess.Setup(x => x.DirectoryExists(It.IsAny<string>()))
                .Returns((string p) => Directory.Exists(p));
            _fileSystemAccess.Setup(x => x.DirectoryGetFiles(_tempDir, "*.*", SearchOption.AllDirectories))
                .Returns([fileA, fileB]);
            _fileSystemAccess.Setup(x => x.FileExists(It.IsAny<string>()))
                .Returns((string p) => File.Exists(p));
            _fileSystemAccess.Setup(x => x.FileMove(It.IsAny<string>(), It.IsAny<string>()))
                .Callback((string s, string d) => File.Move(s, d, overwrite: true));

            _container = PackFileServiceTestHelper.OpenProject(_tempDir, _fileSystemAccess.Object);
            _gameInfo = PackFileServiceTestHelper.PackGame;
        }

        [TearDown]
        public void TearDown()
        {
            _container.Dispose();
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
            if (Directory.Exists(_outputDir))
                Directory.Delete(_outputDir, true);
        }

        // Troy saves mod packs as PFH6, which has a subheader
        [TestCase(Game.Warhammer3, PackFileVersion.PFH5)]
        [TestCase(Game.Troy, PackFileVersion.PFH6)]
        public void SaveToDisk_GeneratesValidPackFile(Game game, PackFileVersion expectedPackFileVersion)
        {
            var outputPath = Path.Combine(_outputDir, "output.pack");
            var gameInfo = GameInformationDatabase.GetGameById(game);
            using var container = new SystemFolderContainer(AssetEditorProjectFileService.GetDefaultPath(_tempDir), game, _fileSystemAccess.Object);

            container.SaveToDisk(outputPath, gameInfo);

            Assert.That(File.Exists(outputPath), Is.True);

            // Verify the .pack can be reloaded
            using var fileStream = File.OpenRead(outputPath);
            using var reader = new BinaryReader(fileStream);
            var loaded = PackFileSerializerLoader.Load(outputPath, fileStream.Length, reader, new CaPackDuplicateFileResolver(), game);

            Assert.That(loaded.Header.Version, Is.EqualTo(expectedPackFileVersion));
            Assert.That(loaded.GetFileCount(), Is.EqualTo(5));
            Assert.That(loaded.FindFile(@"folder\filea.txt"), Is.Not.Null);
            Assert.That(loaded.FindFile(@"fileb.bin"), Is.Not.Null);
            AssertCorruptionDetectionFiles(loaded);
        }

        // So one that has gone, or can't be read, doesn't stop the build
        [Test]
        public void SaveToDisk_DoesNotReadTheFilesExcludedFromThePack()
        {
            var outputPath = Path.Combine(_outputDir, "output.pack");
            var projectFolder = Path.Combine(_tempDir, "folder");
            using var project = new SystemFolderContainer(AssetEditorProjectFileService.GetDefaultPath(projectFolder), Game.Warhammer3, new FileSystemAccess());
            project.ProjectFile.PackIgnoredPaths.Add("filea.txt");
            File.Delete(Path.Combine(projectFolder, "fileA.txt"));

            project.SaveToDisk(outputPath, GameInformationDatabase.GetGameById(Game.Warhammer3));

            Assert.That(File.Exists(outputPath), Is.True);
            Assert.That(project.ContainsFile("filea.txt"), Is.True);
        }

        // A large project would otherwise need as much memory as all its files together
        [Test]
        public void SaveToDisk_ReadsEachFileOnlyWhenItIsWritten()
        {
            var outputPath = Path.Combine(_outputDir, "output.pack");
            var hadStartedWriting = new List<bool>();
            foreach (var file in _container.GetAllFiles().Values)
            {
                var data = file.DataSource.ReadData();
                var source = new Mock<IDataSource>();
                source.Setup(x => x.ReadData()).Returns(() =>
                {
                    hadStartedWriting.Add(File.Exists(outputPath + "_temp"));
                    return data;
                });
                file.DataSource = source.Object;
            }

            _container.SaveToDisk(outputPath, _gameInfo);

            Assert.That(hadStartedWriting, Is.Not.Empty.And.All.True);
        }

        [Test]
        public void SaveToDisk_KeepsTheProjectsFilesReadFromItsFolder()
        {
            var sources = _container.GetAllFiles().ToDictionary(x => x.Key, x => x.Value.DataSource);

            _container.SaveToDisk(Path.Combine(_outputDir, "output.pack"), _gameInfo);

            Assert.That(_container.GetAllFiles().ToDictionary(x => x.Key, x => x.Value.DataSource), Is.EqualTo(sources));
            Assert.That(_container.GetChangedPaths(), Is.Empty);
        }

        [Test]
        public void SaveToDisk_WithAFileThatHasGone_KeepsTheLastPack()
        {
            var outputPath = Path.Combine(_outputDir, "output.pack");
            _container.SaveToDisk(outputPath, _gameInfo);
            var lastPack = File.ReadAllBytes(outputPath);
            File.Delete(Path.Combine(_tempDir, "folder", "fileA.txt"));

            Assert.Throws<FileNotFoundException>(() => _container.SaveToDisk(outputPath, _gameInfo));

            Assert.That(File.ReadAllBytes(outputPath), Is.EqualTo(lastPack));
            Assert.That(File.Exists(outputPath + "_temp"), Is.False);
        }

        // New Project from Packfile keeps both, through the project being closed and opened again. Troy only has PFH6 mod packs.
        [TestCase(Game.Warhammer3, PackFileType.MOVIE, PackFileVersion.PFH5)]
        [TestCase(Game.Warhammer3, PackFileType.BOOT, PackFileVersion.PFH5)]
        [TestCase(Game.Troy, PackFileType.MOVIE, PackFileVersion.PFH5)]
        [TestCase(Game.Troy, PackFileType.MOD, PackFileVersion.PFH6)]
        public void SaveToDisk_KeepsTheTypeAndDependenciesOfThePackItWasMadeFrom(Game game, PackFileType type, PackFileVersion expectedPackFileVersion)
        {
            var outputPath = Path.Combine(_outputDir, "output.pack");
            var pack = PackFileContainer.CreatePackFile("original", game);
            pack.Header.ByteMask = (int)type | PFHFlags.HAS_INDEX_WITH_TIMESTAMPS;
            pack.Header.DependantFiles = ["first.pack", "second.pack"];
            var projectFolder = Path.Combine(_tempDir, "folder");
            using (var project = new SystemFolderContainer(AssetEditorProjectFileService.GetDefaultPath(projectFolder), game, new FileSystemAccess()))
            {
                project.ProjectFile.CopyPackHeader(pack);
                project.SaveSettings();
            }

            using var reopened = new SystemFolderContainer(AssetEditorProjectFileService.GetDefaultPath(projectFolder), game, new FileSystemAccess());
            reopened.SaveToDisk(outputPath, GameInformationDatabase.GetGameById(game));

            using var fileStream = File.OpenRead(outputPath);
            using var reader = new BinaryReader(fileStream);
            var loaded = PackFileSerializerLoader.Load(outputPath, fileStream.Length, reader, new CaPackDuplicateFileResolver(), game);
            Assert.That(loaded.Header.ByteMask, Is.EqualTo((int)type));
            Assert.That(loaded.Header.Version, Is.EqualTo(expectedPackFileVersion));
            Assert.That(loaded.Header.DependantFiles, Is.EqualTo(new[] { "first.pack", "second.pack" }));
            Assert.That(loaded.FindFile("filea.txt")!.DataSource.ReadData(), Is.EqualTo("content A"u8.ToArray()));
        }

        [Test]
        public void SaveToDisk_PackItWasMadeFromIsEncrypted_SavesEncrypted()
        {
            var outputPath = Path.Combine(_outputDir, "output.pack");
            var pack = PackFileContainer.CreatePackFile("original", _gameInfo.Game);
            pack.Header.ByteMask = (int)PackFileType.MOD | PFHFlags.HAS_ENCRYPTED_DATA;
            _container.ProjectFile.CopyPackHeader(pack);

            _container.SaveToDisk(outputPath, _gameInfo);

            using var fileStream = File.OpenRead(outputPath);
            using var reader = new BinaryReader(fileStream);
            var loaded = PackFileSerializerLoader.Load(outputPath, fileStream.Length, reader, new CaPackDuplicateFileResolver(), _gameInfo.Game);
            var source = (PackedFileSource)loaded.FindFile(@"folder\filea.txt")!.DataSource;
            Assert.That(loaded.Header.HasEncryptedData, Is.True);
            Assert.That(source.IsEncrypted, Is.True);
            Assert.That(source.ReadData(), Is.EqualTo("content A"u8.ToArray()));
            var storedBytes = new byte[source.Size];
            fileStream.Position = source.Offset;
            fileStream.ReadExactly(storedBytes);
            var decryptedBytes = source.ReadDataWithoutDecompressing();
            Assert.That(storedBytes, Is.Not.EqualTo(decryptedBytes));
            Assert.That(storedBytes, Is.EqualTo(FileEncryption.Encrypt(decryptedBytes, _gameInfo.Game)));
        }

        [Test]
        public void SaveToDisk_CorruptionDetectionDisabled_DoesNotAddDetectionFiles()
        {
            var outputPath = Path.Combine(_outputDir, "output.pack");
            _container.PackFileSettings.EnablePackFileCorruptionDetection = false;

            _container.SaveToDisk(outputPath, _gameInfo);

            using var fileStream = File.OpenRead(outputPath);
            using var reader = new BinaryReader(fileStream);
            var loaded = PackFileSerializerLoader.Load(outputPath, fileStream.Length, reader, new CaPackDuplicateFileResolver(), _gameInfo.Game);

            Assert.That(loaded.GetFileCount(), Is.EqualTo(2));
            foreach (var detectionFile in CorruptionDetectionFiles)
                Assert.That(loaded.FindFile(detectionFile.Path), Is.Null);
        }

        [Test]
        public void SaveToDisk_ExistingCorruptionDetectionFiles_AreReplacedBeforeSaving()
        {
            var outputPath = Path.Combine(_outputDir, "output.pack");
            foreach (var detectionFile in CorruptionDetectionFiles)
            {
                var absolutePath = Path.Combine(_tempDir, detectionFile.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
                File.WriteAllText(absolutePath, "bad existing content");
                _container.AddOrUpdateFile(detectionFile.Path, PackFile.CreateFromASCII(Path.GetFileName(detectionFile.Path), "bad existing content"));
            }

            _container.SaveToDisk(outputPath, _gameInfo);

            using var fileStream = File.OpenRead(outputPath);
            using var reader = new BinaryReader(fileStream);
            var loaded = PackFileSerializerLoader.Load(outputPath, fileStream.Length, reader, new CaPackDuplicateFileResolver(), _gameInfo.Game);

            AssertCorruptionDetectionFiles(loaded);
        }

        [Test]
        public void SaveToDisk_ContainerRemainsActive()
        {
            var outputPath = Path.Combine(_outputDir, "output.pack");

            _container.SaveToDisk(outputPath, _gameInfo);

            // Container should still work normally
            Assert.That(_container.GetFileCount(), Is.EqualTo(2));
            Assert.That(_container.FindFile(@"folder\fileA.txt"), Is.Not.Null);
            Assert.That(_container.SystemFilePath, Is.EqualTo(_tempDir));
        }

        [Test]
        public void SaveToDisk_LockedFile_ThrowsIOException()
        {
            var outputPath = Path.Combine(_outputDir, "locked.pack");

            // Create and lock the file
            using var lockStream = new FileStream(outputPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);

            Assert.Throws<IOException>(() => _container.SaveToDisk(outputPath, _gameInfo));
        }

        [Test]
        public void SaveToDisk_MissingOutputFolder_ThrowsUserReadableIOException()
        {
            var outputPath = Path.Combine(_outputDir, "missing", "output.pack");

            var ex = Assert.Throws<IOException>(() => _container.SaveToDisk(outputPath, _gameInfo));

            Assert.That(ex!.Message, Does.Contain("Packfile output folder does not exist"));
        }

        [Test]
        public void SaveToDisk_FileContentPreserved()
        {
            var outputPath = Path.Combine(_outputDir, "output.pack");

            _container.SaveToDisk(outputPath, _gameInfo);

            using var fileStream = File.OpenRead(outputPath);
            using var reader = new BinaryReader(fileStream);
            var loaded = PackFileSerializerLoader.Load(outputPath, fileStream.Length, reader, new CaPackDuplicateFileResolver(), _gameInfo.Game);

            var fileA = loaded.FindFile(@"folder\filea.txt");
            Assert.That(fileA, Is.Not.Null);

            var dataA = ((PackedFileSource)fileA!.DataSource).ReadData(fileStream);
            Assert.That(System.Text.Encoding.UTF8.GetString(dataA), Is.EqualTo("content A"));

            var fileB = loaded.FindFile(@"fileb.bin");
            Assert.That(fileB, Is.Not.Null);

            var dataB = ((PackedFileSource)fileB!.DataSource).ReadData(fileStream);
            Assert.That(dataB, Is.EqualTo(new byte[] { 1, 2, 3, 4, 5 }));
        }

        // ──────────────────────────────────────────────────────────────────────
        // B2 — Saving the pack INTO the watched folder must not ingest the produced
        // .pack into the container itself.
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void B2_SaveIntoWatchedFolder_DoesNotIngestOwnPack()
        {
            var mockWatcher = new Mock<IFileSystemWatcher>();
            var outputPath = Path.Combine(_tempDir, "selfsave.pack");

            // As Windows reports the new pack
            _fileSystemAccess.Setup(x => x.FileMove(It.IsAny<string>(), It.IsAny<string>()))
                .Callback((string s, string d) =>
                {
                    File.Move(s, d, overwrite: true);
                    mockWatcher.Raise(w => w.Created += null,
                        new FileSystemEventArgs(WatcherChangeTypes.Created, _tempDir, Path.GetFileName(d)));
                });

            var container = PackFileServiceTestHelper.OpenProject(_tempDir, _fileSystemAccess.Object, mockWatcher.Object);
            try
            {
                var initialCount = container.GetFileCount();

                container.SaveToDisk(outputPath, _gameInfo);
                container.ProcessPendingEvents(null);

                Assert.That(container.ContainsFile("selfsave.pack"), Is.False,
                    "The saved .pack must not be ingested into its own container.");
                Assert.That(container.GetFileCount(), Is.EqualTo(initialCount));
            }
            finally
            {
                container.Dispose();
            }
        }

        // ──────────────────────────────────────────────────────────────────────
        // B14 — The saved pack header version is PFH5 (current intended behaviour).
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void B14_SaveToDisk_WritesPfh5Header()
        {
            var outputPath = Path.Combine(_outputDir, "versioned.pack");

            _container.SaveToDisk(outputPath, _gameInfo);

            using var fileStream = File.OpenRead(outputPath);
            using var reader = new BinaryReader(fileStream);
            var loaded = PackFileSerializerLoader.Load(outputPath, fileStream.Length, reader, new CaPackDuplicateFileResolver(), _gameInfo.Game);

            Assert.That(loaded.Header, Is.Not.Null);
            Assert.That(loaded.Header!.Version, Is.EqualTo(PackFileVersion.PFH5));
        }

        private static void AssertCorruptionDetectionFiles(PackFileContainer loaded)
        {
            foreach (var detectionFile in CorruptionDetectionFiles)
            {
                var packFile = loaded.FindFile(detectionFile.Path);
                Assert.That(packFile, Is.Not.Null, $"Expected corruption detection file '{detectionFile.Path}'");
                var content = System.Text.Encoding.UTF8.GetString(packFile!.DataSource.ReadData());
                Assert.That(content, Is.EqualTo(detectionFile.Content));
            }
        }
    }
}
