using System.Text;
using Shared.ByteParsing;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Settings;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    // Saving a pack that was opened from disk, where its files still read from that same file
    [TestFixture]
    internal class PackFileContainerTests_SaveSafety
    {
        private static readonly GameInformation s_wh3 = GameInformationDatabase.GetGameById(Game.Warhammer3);

        [Test]
        public void SaveToDisk_UsesTheRegisteredGameConfiguration()
        {
            var service = PackFileServiceTestHelper.Create(settingsService: new ApplicationSettingsService(Game.Warhammer3));
            var pack = (PackFileContainer)service.CreateNewPackFileContainer("test", PackFileCAType.MOD);
            var content = new string('A', 5000);
            service.AddFilesToPack(pack, [new NewPackFileEntry("", PackFile.CreateFromASCII("file.txt", content))]);
            var supplied = new GameInformation
            {
                Game = Game.Warhammer3,
                DisplayName = "Caller override",
                PackFileVersion = PackFileVersion.PFH8,
                DefaultCompressionFormat = CompressionFormat.Zstd
            };
            var output = Path.Combine(_dir, "registered-game.pack");

            pack.SaveToDisk(output, false, supplied);

            Assert.That(pack.Header.Version, Is.EqualTo(s_wh3.PackFileVersion));
            Assert.That(Encoding.ASCII.GetString(pack.FindFile("file.txt")!.DataSource.ReadData()), Is.EqualTo(content));
        }

        [Test]
        public void SavePack_IgnoredInvalidSource_IsNotProcessed()
        {
            var service = PackFileServiceTestHelper.Create(settingsService: PackFileServiceTestHelper.CreateSettings());
            var pack = service.CreateNewPackFileContainer("test", PackFileCAType.MOD);
            var parent = new PackedFileSourceParent { FilePath = "missing.pack", Game = Game.Unknown };
            service.AddFilesToPack(pack,
            [
                new NewPackFileEntry("", PackFile.CreateFromASCII("keep.txt", "KEEP")),
                new NewPackFileEntry("", new PackFile("skip.txt", new PackedFileSource(parent, 0, 1, false, false, CompressionFormat.None, 0)))
            ]);
            pack.PackFileSettings.IgnoredFilesWhenSerializing.Add("skip.txt");
            var output = Path.Combine(_dir, "ignored-source.pack");

            service.SavePackContainer(pack, output, false);

            var loaded = LoadFromDisk(output);
            Assert.That(loaded.FindFile("skip.txt"), Is.Null);
            Assert.That(ReadText(loaded, "keep.txt"), Is.EqualTo("KEEP"));
        }

        [Test]
        public void SaveFile_MismatchedProject_DoesNotWrite()
        {
            var folder = Path.Combine(_dir, "project");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "file.txt");
            File.WriteAllText(path, "BEFORE");
            using var project = new SystemFolderContainer(folder, Game.Warhammer3, new Shared.Core.Services.FileSystemAccess());
            var service = PackFileServiceTestHelper.Create(settingsService: new ApplicationSettingsService(Game.Warhammer3));
            service.SetEditablePack(project);
            project.PackFileSettings.Game = Game.Warhammer2;

            Assert.Throws<GameMismatchException>(() => service.SaveFile(project.FindFile("file.txt")!, Encoding.ASCII.GetBytes("AFTER")));
            Assert.That(File.ReadAllText(path), Is.EqualTo("BEFORE"));
        }

        private static readonly (string Path, string Content)[] s_files =
        [
            (@"db\units_tables\mymod", new string('D', 300)),
            (@"text\db\mymod.loc", new string('L', 200)),
            (@"variantmeshes\unit.rigid_model_v2", new string('M', 500)),
            (@"variantmeshes\unit.wsmodel", new string('W', 400)),
        ];

        private string _dir = null!;
        private string _packPath = null!;

        [SetUp]
        public void Setup()
        {
            _dir = Path.Combine(Path.GetTempPath(), "PackSaveSafety_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _packPath = Path.Combine(_dir, "mymod.pack");

            var seed = PackFileServiceTestHelper.CreatePackFile("mymod", _packPath);
            foreach (var (path, content) in s_files)
                seed.AddOrUpdateFile(path, PackFile.CreateFromASCII(Path.GetFileName(path), content));
            seed.SaveToDisk(_packPath, false, s_wh3);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
        }

        [Test]
        public void SaveToDisk_FailsPartway_FilesStillReadTheOriginalPack()
        {
            var pack = LoadFromDisk(_packPath);
            var bytesBefore = File.ReadAllBytes(_packPath);

            // Sorts after every other file, so they have all been written to the temp file before this throws
            pack.AddOrUpdateFile(@"zzz\broken.txt", new PackFile("broken.txt", new ThrowingSource()));

            Assert.Throws<IOException>(() => pack.SaveToDisk(_packPath, false, s_wh3));

            Assert.That(File.ReadAllBytes(_packPath), Is.EqualTo(bytesBefore));
            Assert.That(File.Exists(_packPath + "_temp"), Is.False);
            foreach (var (path, content) in s_files)
                Assert.That(ReadText(pack, path), Is.EqualTo(content), path);
        }

        [Test]
        public void SaveToDisk_Succeeds_FilesReadTheNewPack()
        {
            var pack = LoadFromDisk(_packPath);
            pack.AddOrUpdateFile(@"variantmeshes\new.txt", PackFile.CreateFromASCII("new.txt", "NEW"));

            pack.SaveToDisk(_packPath, false, s_wh3);

            foreach (var (path, content) in s_files)
                Assert.That(ReadText(pack, path), Is.EqualTo(content), path);
            Assert.That(ReadText(pack, @"variantmeshes\new.txt"), Is.EqualTo("NEW"));

            var reloaded = LoadFromDisk(_packPath);
            Assert.That(reloaded.GetFileCount(), Is.EqualTo(s_files.Length + 1));
        }

        [Test]
        public void PackRewrittenOnDisk_SameLength_ReadsAndSaveRefuse()
        {
            var pack = LoadFromDisk(_packPath);
            pack.AddOrUpdateFile(@"variantmeshes\edited.txt", PackFile.CreateFromASCII("edited.txt", "EDIT"));

            // Another program saves the pack: same length, so the old size-only check let this through
            var rewritten = File.ReadAllBytes(_packPath);
            rewritten[^1] ^= 0xFF;
            File.WriteAllBytes(_packPath, rewritten);
            File.SetLastWriteTimeUtc(_packPath, DateTime.UtcNow.AddMinutes(1));

            var file = pack.FindFile(s_files[0].Path)!;
            Assert.Throws<PackFileChangedOnDiskException>(() => file.DataSource.ReadData());
            Assert.Throws<PackFileChangedOnDiskException>(() => pack.SaveToDisk(_packPath, false, s_wh3));
            Assert.That(File.ReadAllBytes(_packPath), Is.EqualTo(rewritten));
        }

        [Test]
        public void PackRewrittenOnDisk_UntrackedPack_StillReads()
        {
            // CA packs and other containers that never asked for tracking are not checked
            var pack = LoadFromDisk(_packPath, trackChanges: false);
            File.SetLastWriteTimeUtc(_packPath, DateTime.UtcNow.AddMinutes(1));

            Assert.That(ReadText(pack, s_files[0].Path), Is.EqualTo(s_files[0].Content));
        }

        [Test]
        public void SaveToDisk_AllFilesFollowSelectedGamesCompressionRules()
        {
            var pack = LoadFromDisk(_packPath);

            // An untouched uncompressed entry must also follow the selected game's compression rules.
            var blobPath = Path.Combine(_dir, "blob.bin");
            var luaContent = new string('S', 600);
            File.WriteAllText(blobPath, luaContent);
            var blobParent = new PackedFileSourceParent { FilePath = blobPath, Game = Game.Warhammer3 };
            pack.AddOrUpdateFile(@"script\mymod.lua", new PackFile("mymod.lua", new PackedFileSource(blobParent, 0, luaContent.Length, false, false, CompressionFormat.None, 0)));

            pack.AddOrUpdateFile(@"script\edited.lua", PackFile.CreateFromASCII("edited.lua", new string('E', 600)));
            pack.SaveToDisk(_packPath, false, s_wh3);

            var reloaded = LoadFromDisk(_packPath);
            foreach (var (path, content) in s_files)
                Assert.That(ReadText(reloaded, path), Is.EqualTo(content), path);

            var lua = (PackedFileSource)reloaded.FindFile(@"script\mymod.lua")!.DataSource;
            Assert.That(lua.CompressionFormat, Is.EqualTo(CompressionFormat.Zstd));
            Assert.That(ReadText(reloaded, @"script\mymod.lua"), Is.EqualTo(luaContent));

            var edited = (PackedFileSource)reloaded.FindFile(@"script\edited.lua")!.DataSource;
            Assert.That(edited.CompressionFormat, Is.EqualTo(CompressionFormat.Zstd));
        }

        [Test]
        public void SaveToDisk_ForDifferentGame_ThrowsWithoutWriting()
        {
            var pack = LoadFromDisk(_packPath);
            var original = File.ReadAllBytes(_packPath);
            var outputPath = Path.Combine(_dir, "mismatched.pack");

            Assert.Throws<GameMismatchException>(() => pack.SaveToDisk(outputPath, false,
                GameInformationDatabase.GetGameById(Game.Warhammer2)));

            Assert.That(File.Exists(outputPath), Is.False);
            Assert.That(File.Exists(outputPath + "_temp"), Is.False);
            Assert.That(File.ReadAllBytes(_packPath), Is.EqualTo(original));
            Assert.That(pack.PackFileSettings.Game, Is.EqualTo(Game.Warhammer3));
        }

        [TestCase(CompressionFormat.Lzma1)]
        [TestCase(CompressionFormat.Lz4)]
        [TestCase(CompressionFormat.Zstd)]
        public void ReadData_UsesSelectedGamesPayloadLayoutWithoutDetectingAnAlternative(CompressionFormat format)
        {
            var content = Encoding.ASCII.GetBytes(new string('A', 5000));
            var path = Path.Combine(_dir, "compressed.bin");
            var prefixed = FileCompression.Compress(content, format, true);
            File.WriteAllBytes(path, prefixed);
            var parent = new PackedFileSourceParent { FilePath = path, Game = Game.Warhammer3 };
            var source = new PackedFileSource(parent, 0, prefixed.Length, false, true, format, (uint)content.Length);

            Assert.That(source.ReadData(), Is.EqualTo(content));

            var prefixless = FileCompression.Compress(content, format, false);
            File.WriteAllBytes(path, prefixless);
            source = new PackedFileSource(parent, 0, prefixless.Length, false, true, format, (uint)content.Length);

            Assert.That(() => source.ReadData(), Throws.Exception);
        }

        // Whether compressed data starts with its uncompressed size depends on the pack's version, not the game's:
        // a PFH6 pack opened as Warhammer II (PFH5) has none, a PFH5 pack opened as a PFH8 game has one
        [TestCase(PackFileVersion.PFH6, Game.Warhammer2)]
        [TestCase(PackFileVersion.PFH5, Game.FruitOfTheDragon)]
        public void ReadData_FollowsThePacksOwnVersion_UnderAGameOfAnother(PackFileVersion version, Game openedAs)
        {
            var content = new string('A', 5000);
            var writtenAs = new GameInformation
            {
                Game = Game.Warhammer3,
                DisplayName = "Test game",
                PackFileVersion = version,
                DefaultCompressionFormat = CompressionFormat.Lz4,
            };
            var container = PackFileServiceTestHelper.CreatePackFile("test", "test.pack", version);
            container.AddOrUpdateFile("file.txt", PackFile.CreateFromASCII("file.txt", content));
            using var written = new MemoryStream();
            using (var writer = new BinaryWriter(written, Encoding.UTF8, leaveOpen: true))
                Shared.Core.PackFiles.Serialization.PackFileSerializerWriter.SaveToByteArray("test.pack", container, writer, writtenAs);
            var path = Path.Combine(_dir, "other-version.pack");
            File.WriteAllBytes(path, written.ToArray());

            using var stream = File.OpenRead(path);
            using var reader = new BinaryReader(stream);
            var loaded = Shared.Core.PackFiles.Serialization.PackFileSerializerLoader.Load(path, stream.Length, reader, new CaPackDuplicateFileResolver(), openedAs);

            var source = (PackedFileSource)loaded.FindFile("file.txt")!.DataSource;
            Assert.That(source.IsCompressed, Is.True);
            Assert.That(Encoding.ASCII.GetString(source.ReadData()), Is.EqualTo(content));
        }

        internal static PackFileContainer LoadFromDisk(string packPath, bool trackChanges = true) =>
            PackFileServiceTestHelper.LoadPack(packPath, trackChanges);

        internal static string ReadText(PackFileContainer pack, string path)
        {
            var file = pack.FindFile(path);
            Assert.That(file, Is.Not.Null, path);
            return Encoding.ASCII.GetString(file!.DataSource.ReadData());
        }

        internal class ThrowingSource : IDataSource
        {
            public long Size => 10;
            public CompressionFormat CompressionFormat => CompressionFormat.None;
            public byte[] ReadData() => throw new IOException("Simulated read failure");
            public byte[] PeekData(int size) => throw new IOException("Simulated read failure");
            public ByteChunk ReadDataAsChunk() => throw new IOException("Simulated read failure");
        }
    }
}
