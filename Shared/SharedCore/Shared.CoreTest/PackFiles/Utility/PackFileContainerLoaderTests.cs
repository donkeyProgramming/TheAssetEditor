using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.TestUtility;
using Test.TestingUtility.TestUtility;

namespace Shared.CoreTest.PackFiles.Utility
{
    internal class PackFileContainerLoaderTests
    {
        private const int PackTypeOffset = 4;

        private string _tempGameDir;
        private Mock<IStandardDialogs> _dialogs;
        private Mock<IWaitCursor> _waitCursor;
        private LocalizationManager _localizationManager;
        private ApplicationSettingsService _settingsService;
        private InMemoryPackFileContainerCacheHelper _cacheHelper;

        [SetUp]
        public void Setup()
        {
            _tempGameDir = Path.Combine(Path.GetTempPath(), "AE_LoaderTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempGameDir);

            // Copy the Karl pack file into the temp game dir and touch it to get a unique fingerprint
            var karlPackSource = PathHelper.GetDataFile("Karl_and_celestialgeneral.pack");
            var destPath = Path.Combine(_tempGameDir, "Karl_and_celestialgeneral.pack");
            File.Copy(karlPackSource, destPath);
            File.SetLastWriteTimeUtc(destPath, DateTime.UtcNow);
            File.WriteAllText(Path.Combine(_tempGameDir, "manifest.txt"), "Karl_and_celestialgeneral.pack\t1\t1");

            _dialogs = new Mock<IStandardDialogs>();
            _waitCursor = new Mock<IWaitCursor>();
            _dialogs.Setup(d => d.ShowWaitCursor()).Returns(_waitCursor.Object);

            _localizationManager = new LocalizationManager();

            _settingsService = new ApplicationSettingsService(Game.Warhammer3);
            _settingsService.CurrentSettings.GameDirectories.Add(new ApplicationSettings.GamePathPair(Game.Warhammer3, _tempGameDir));

            _cacheHelper = new InMemoryPackFileContainerCacheHelper();
        }

        [TearDown]
        public void TearDown()
        {
            _cacheHelper.Dispose();

            if (Directory.Exists(_tempGameDir))
                Directory.Delete(_tempGameDir, true);
        }

        private PackFileContainerLoader CreateLoader() => new PackFileContainerLoader(_settingsService, _dialogs.Object, _localizationManager, _cacheHelper, new FolderSnapshotContainerFactory(_settingsService));

        [TestCase(Game.Unknown)]
        [TestCase(Game.RomeRemastered)]
        public void LoadPack_InvalidActiveGame_ThrowsBeforeReading(Game game)
        {
            _settingsService.CurrentSettings.ActiveGame = game;
            var loader = CreateLoader();

            Assert.Throws<InvalidOperationException>(() => loader.CreateFromPackFile(PackFileContainerType.Normal, "missing.pack", false));
            Assert.Throws<InvalidOperationException>(() => loader.CreateFromSystemFolder(_tempGameDir));
        }

        [Test]
        public void LoadGameFiles_UnknownActiveGame_ThrowsBeforeLoading()
        {
            var loader = CreateLoader();

            _settingsService.CurrentSettings.ActiveGame = Game.Unknown;
            Assert.Throws<InvalidOperationException>(() => loader.CreateFromGame(PackFileContainerType.Normal));
        }

        [Test]
        public void LoadAllCaFiles_NoGameDirectoryConfigured_ReturnsNull()
        {
            _settingsService.CurrentSettings.GameDirectories.Clear();
            var loader = CreateLoader();

            var result = loader.CreateFromGame(PackFileContainerType.Database);

            Assert.That(result, Is.Null);
        }

        // v0.79 threw DirectoryNotFoundException here, so AE crashed on startup before Settings could fix the folder
        [Test]
        public void LoadAllCaFiles_GameDirectoryDoesNotExist_ReturnsNull()
        {
            _settingsService.CurrentSettings.GameDirectories.Clear();
            _settingsService.CurrentSettings.GameDirectories.Add(new ApplicationSettings.GamePathPair(Game.Warhammer3, Path.Combine(_tempGameDir, "not_there")));
            var loader = CreateLoader();

            var result = loader.CreateFromGame(PackFileContainerType.Database);

            Assert.That(result, Is.Null);
        }

        [TestCase(PackFileContainerType.Database)]
        [TestCase(PackFileContainerType.Normal)]
        public void LoadAllCaFiles_NoManifest_OnlyModPacks_ReturnsNull(PackFileContainerType type)
        {
            File.Delete(Path.Combine(_tempGameDir, "manifest.txt"));
            var packPath = Path.Combine(_tempGameDir, "Karl_and_celestialgeneral.pack");
            var packBytes = File.ReadAllBytes(packPath);
            packBytes[PackTypeOffset] = (byte)PackFileType.MOD;
            File.WriteAllBytes(packPath, packBytes);

            var result = CreateLoader().CreateFromGame(type);

            Assert.That(result, Is.Null);
            _dialogs.Verify(d => d.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _dialogs.Verify(d => d.ShowWaitCursor(), Times.Never);
        }

        [TestCase(PackFileContainerType.Database, false)]
        [TestCase(PackFileContainerType.Database, true)]
        [TestCase(PackFileContainerType.Normal, false)]
        [TestCase(PackFileContainerType.Normal, true)]
        public void LoadAllCaFiles_NoPackFiles_ReturnsNull(PackFileContainerType type, bool hasManifest)
        {
            File.Delete(Path.Combine(_tempGameDir, "Karl_and_celestialgeneral.pack"));
            if (hasManifest)
                File.WriteAllText(Path.Combine(_tempGameDir, "manifest.txt"), "");
            else
                File.Delete(Path.Combine(_tempGameDir, "manifest.txt"));

            var result = CreateLoader().CreateFromGame(type);

            Assert.That(result, Is.Null);
            _dialogs.Verify(d => d.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _dialogs.Verify(d => d.ShowWaitCursor(), Times.Never);
        }

        [Test]
        public void LoadAllCaFiles_NoManifest_SkipsModPacks()
        {
            File.Delete(Path.Combine(_tempGameDir, "manifest.txt"));
            var releasePackPath = Path.Combine(_tempGameDir, "release.pack");
            var releasePackBytes = File.ReadAllBytes(Path.Combine(_tempGameDir, "Karl_and_celestialgeneral.pack"));
            releasePackBytes[PackTypeOffset] = (byte)PackFileType.RELEASE;
            File.WriteAllBytes(releasePackPath, releasePackBytes);
            var loader = CreateLoader();

            var result = loader.CreateFromGame(PackFileContainerType.Database);

            var sourcePackPaths = result!.GetAllFiles().Values.Select(x => ((PackedFileSource)x.DataSource).Parent.FilePath).Distinct();
            Assert.That(sourcePackPaths, Is.EqualTo(new[] { releasePackPath }));
        }

        [Test]
        public void LoadAllCaFiles_NoManifest_LoadsReleasePacks()
        {
            File.Delete(Path.Combine(_tempGameDir, "manifest.txt"));
            var packPath = Path.Combine(_tempGameDir, "Karl_and_celestialgeneral.pack");
            var packBytes = File.ReadAllBytes(packPath);

            packBytes[PackTypeOffset] = (byte)PackFileType.RELEASE;
            File.WriteAllBytes(packPath, packBytes);
            var loader = CreateLoader();

            var result = loader.CreateFromGame(PackFileContainerType.Database);

            Assert.That(result!.GetAllFiles(), Is.Not.Empty);
        }

        [Test]
        public void LoadAllCaFiles_ManifestListsModPack_LoadsIt()
        {
            var loader = CreateLoader();

            var result = loader.CreateFromGame(PackFileContainerType.Database);

            Assert.That(result!.GetAllFiles(), Is.Not.Empty);
        }

        [Test]
        public void IsCaPack_ManifestListsIt_IsTrue()
        {
            Assert.That(CreateLoader().IsCaPack(Path.Combine(_tempGameDir, "Karl_and_celestialgeneral.pack")), Is.True);
        }

        [Test]
        public void IsCaPack_ManifestDoesNotListIt_IsFalse()
        {
            var modPackPath = Path.Combine(_tempGameDir, "mymod.pack");
            File.Copy(Path.Combine(_tempGameDir, "Karl_and_celestialgeneral.pack"), modPackPath);

            Assert.That(CreateLoader().IsCaPack(modPackPath), Is.False);
        }

        [Test]
        public void IsCaPack_OutsideTheGameFolder_IsFalse()
        {
            var otherFolder = Path.Combine(_tempGameDir, "elsewhere");
            Directory.CreateDirectory(otherFolder);
            var packPath = Path.Combine(otherFolder, "Karl_and_celestialgeneral.pack");
            File.Copy(Path.Combine(_tempGameDir, "Karl_and_celestialgeneral.pack"), packPath);

            Assert.That(CreateLoader().IsCaPack(packPath), Is.False);
        }

        [TestCase(PackFileType.RELEASE, true)]
        [TestCase(PackFileType.MOD, false)]
        public void IsCaPack_NoManifest_IsTrueForAReleasePack(PackFileType packType, bool isGamePack)
        {
            File.Delete(Path.Combine(_tempGameDir, "manifest.txt"));
            var packPath = Path.Combine(_tempGameDir, "Karl_and_celestialgeneral.pack");
            var packBytes = File.ReadAllBytes(packPath);
            packBytes[PackTypeOffset] = (byte)packType;
            File.WriteAllBytes(packPath, packBytes);

            Assert.That(CreateLoader().IsCaPack(packPath), Is.EqualTo(isGamePack));
        }

        [Test]
        public void LoadAllCaFiles_NoCacheExists_ShowsNotFoundDialogAndWaitCursor()
        {
            var loader = CreateLoader();

            var result = loader.CreateFromGame(PackFileContainerType.Database);

            Assert.That(result, Is.Not.Null);
            Assert.That(result!.PackFileSettings.Game, Is.EqualTo(Game.Warhammer3));

            // Single combined dialog: reason + building message
            _dialogs.Verify(d => d.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);

            // Should show wait cursor
            _dialogs.Verify(d => d.ShowWaitCursor(), Times.Once);
            _waitCursor.Verify(w => w.Dispose(), Times.Once);
        }

        [Test]
        public void LoadAllCaFiles_CacheExists_NoDialogShown()
        {
            var loader = CreateLoader();

            // First call builds the cache
            var firstResult = loader.CreateFromGame(PackFileContainerType.Database);
            Assert.That(firstResult, Is.Not.Null);

            _dialogs.Invocations.Clear();

            // Second call should use cache - no dialogs
            var secondResult = loader.CreateFromGame(PackFileContainerType.Database);
            Assert.That(secondResult, Is.Not.Null);

            _dialogs.Verify(d => d.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _dialogs.Verify(d => d.ShowWaitCursor(), Times.Never);
            Assert.That(secondResult!.PackFileSettings.Game, Is.EqualTo(Game.Warhammer3));
        }

        [Test]
        public void LoadAllCaFiles_CacheCorrupted_ShowsCorruptedDialog()
        {
            var loader = CreateLoader();

            // First call builds the cache
            var firstResult = loader.CreateFromGame(PackFileContainerType.Database);
            Assert.That(firstResult, Is.Not.Null);

            // Corrupt the cache via the in-memory helper
            var packFiles = Directory.GetFiles(_tempGameDir, "*.pack").ToList();
            var fingerprint = _cacheHelper.ComputeFingerprint(packFiles);
            var gameInformation = GameInformationDatabase.GetGameById(Game.Warhammer3);
            var cacheFilePath = _cacheHelper.GetCacheFilePath($"All Game Packs - {gameInformation.DisplayName}", fingerprint);
            _cacheHelper.CorruptCache(cacheFilePath);

            _dialogs.Invocations.Clear();

            // Load again — should detect corruption
            var secondResult = loader.CreateFromGame(PackFileContainerType.Database);
            Assert.That(secondResult, Is.Not.Null);

            // Single combined dialog: reason + building message
            _dialogs.Verify(d => d.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            _dialogs.Verify(d => d.ShowWaitCursor(), Times.Once);
        }

        [Test]
        public void LoadAllCaFiles_DataChanged_ShowsDialogsAndRebuildsCache()
        {
            var loader = CreateLoader();

            // First call builds the cache
            var firstResult = loader.CreateFromGame(PackFileContainerType.Database);
            Assert.That(firstResult, Is.Not.Null);

            // Add a new pack file to the game dir to change the fingerprint
            var newPackPath = Path.Combine(_tempGameDir, "extra.pack");
            File.Copy(Path.Combine(_tempGameDir, "Karl_and_celestialgeneral.pack"), newPackPath);
            File.AppendAllText(Path.Combine(_tempGameDir, "manifest.txt"), "\nextra.pack\t1\t1");

            _dialogs.Invocations.Clear();

            // Load again — fingerprint changed, new fingerprint has no cache file
            var secondResult = loader.CreateFromGame(PackFileContainerType.Database);
            Assert.That(secondResult, Is.Not.Null);

            // Single combined dialog: reason + building message
            _dialogs.Verify(d => d.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            _dialogs.Verify(d => d.ShowWaitCursor(), Times.Once);
        }

        [Test]
        public void CreateFromPackFile_TroyModPackUnderAnotherGame_SaysWhichGameToSelect()
        {
            var path = Path.Combine(_tempGameDir, "troy.pack");
            var troy = GameInformationDatabase.GetGameById(Game.Troy);
            var pack = PackFileContainer.CreatePackFile("troy", Game.Troy, null, troy.GetPackFileVersion(PackFileType.MOD));
            pack.Header.ByteMask = (int)PackFileType.MOD;
            pack.AddOrUpdateFile("a.txt", new PackFile("a.txt", new MemorySource([1, 2, 3])));
            pack.SaveToDisk(path, troy);

            var error = Assert.Throws<GameMismatchException>(() => CreateLoader().CreateFromPackFile(PackFileContainerType.Normal, path, false));
            Assert.That(error!.Message, Does.Contain("Select Troy"));
        }

        [Test]
        public void LoadAllCaFiles_WaitCursorActive_DuringBuild()
        {
            var waitCursorCreated = false;
            var waitCursorDisposed = false;
            var dialogShownBeforeWaitCursor = false;

            _dialogs.Setup(d => d.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()))
                .Callback(() =>
                {
                    // Dialog is shown BEFORE wait cursor is created
                    if (!waitCursorCreated)
                        dialogShownBeforeWaitCursor = true;
                });

            _dialogs.Setup(d => d.ShowWaitCursor())
                .Returns(() =>
                {
                    waitCursorCreated = true;
                    return _waitCursor.Object;
                });

            _waitCursor.Setup(w => w.Dispose())
                .Callback(() => waitCursorDisposed = true);

            var loader = CreateLoader();
            loader.CreateFromGame(PackFileContainerType.Database);

            Assert.That(dialogShownBeforeWaitCursor, Is.True, "Dialog should be shown before wait cursor starts");
            Assert.That(waitCursorCreated, Is.True, "Wait cursor should have been created");
            Assert.That(waitCursorDisposed, Is.True, "Wait cursor should have been disposed");
        }

        private string WritePack(string fileName, params (string Path, string Content)[] files)
        {
            var path = Path.Combine(_tempGameDir, fileName);
            var container = PackFileServiceTestHelper.CreatePackFile(Path.GetFileNameWithoutExtension(fileName), path);
            foreach (var (filePath, content) in files)
                container.AddOrUpdateFile(filePath, PackFile.CreateFromASCII(Path.GetFileName(filePath), content));
            PackFileServiceTestHelper.SavePack(container, path);
            return path;
        }

        private void WriteGamePack(string fileName, PackFileType packType, params string[] filePaths)
        {
            var content = Path.GetFileNameWithoutExtension(fileName);
            var path = Path.Combine(_tempGameDir, fileName);
            var container = PackFileServiceTestHelper.CreatePackFile(content, path);
            foreach (var filePath in filePaths)
                container.AddOrUpdateFile(filePath, PackFile.CreateFromASCII(Path.GetFileName(filePath), content));
            PackFileServiceTestHelper.SavePack(container, path);

            var bytes = File.ReadAllBytes(path);
            bytes[PackTypeOffset] = (byte)packType;
            File.WriteAllBytes(path, bytes);
            File.AppendAllText(Path.Combine(_tempGameDir, "manifest.txt"), $"\n{fileName}\t1\t1");
        }

        // Each file written by WriteGamePack holds the name of its pack
        private static string GetPackThatWon(IPackFileContainer container, string filePath) =>
            System.Text.Encoding.ASCII.GetString(container.FindFile(filePath)!.DataSource.ReadData());

        [TestCase(PackFileContainerType.Database)]
        [TestCase(PackFileContainerType.Normal)]
        public void CreateFromGame_FileInSeveralPacks_HigherTypeWinsThenLaterName(PackFileContainerType type)
        {
            WriteGamePack("e_boot.pack", PackFileType.BOOT, @"text\a.txt");
            WriteGamePack("d_release.pack", PackFileType.RELEASE, @"text\a.txt", @"text\b.txt", @"text\d.txt");
            WriteGamePack("c_release.pack", PackFileType.RELEASE, @"text\d.txt");
            WriteGamePack("b_patch.pack", PackFileType.PATCH, @"text\a.txt", @"text\b.txt");
            WriteGamePack("a_movie.pack", PackFileType.MOVIE, @"text\a.txt");

            var container = CreateLoader().CreateFromGame(type)!;

            Assert.That(GetPackThatWon(container, @"text\a.txt"), Is.EqualTo("a_movie"));
            Assert.That(GetPackThatWon(container, @"text\b.txt"), Is.EqualTo("b_patch"));
            Assert.That(GetPackThatWon(container, @"text\d.txt"), Is.EqualTo("d_release"));
        }

        [TestCase(PackFileContainerType.Database, GameLanguage.SameAsGame, "local_en", false)]
        [TestCase(PackFileContainerType.Database, GameLanguage.French, "local_fr", true)]
        [TestCase(PackFileContainerType.Normal, GameLanguage.SameAsGame, "local_en", false)]
        [TestCase(PackFileContainerType.Normal, GameLanguage.French, "local_fr", true)]
        public void CreateFromGame_GameLanguage_LoadsOnlyThatLanguagesText(PackFileContainerType type, GameLanguage gameLanguage, string expectedPack, bool hasFrenchOnlyFile)
        {
            WriteGamePack("local_en.pack", PackFileType.RELEASE, @"text\a.txt");
            WriteGamePack("local_fr.pack", PackFileType.RELEASE, @"text\a.txt", @"text\french.txt");
            _settingsService.CurrentSettings.GameLanguage = gameLanguage;

            var container = CreateLoader().CreateFromGame(type)!;

            Assert.That(GetPackThatWon(container, @"text\a.txt"), Is.EqualTo(expectedPack));
            Assert.That(container.FindFile(@"text\french.txt") != null, Is.EqualTo(hasFrenchOnlyFile));
        }

        [TestCase(PackFileContainerType.Database)]
        [TestCase(PackFileContainerType.Normal)]
        public void CreateFromGame_TextAlsoInAPackForNoLanguage_HigherTypeWins(PackFileContainerType type)
        {
            WriteGamePack("data_a.pack", PackFileType.RELEASE, @"text\lower.txt", @"text\only_english.txt");
            WriteGamePack("data_z.pack", PackFileType.PATCH, @"text\higher.txt");
            WriteGamePack("local_en.pack", PackFileType.RELEASE, @"text\lower.txt", @"text\higher.txt", @"text\only_english.txt");
            WriteGamePack("local_fr.pack", PackFileType.RELEASE, @"text\lower.txt", @"text\higher.txt");
            _settingsService.CurrentSettings.GameLanguage = GameLanguage.French;

            var container = CreateLoader().CreateFromGame(type)!;

            Assert.That(GetPackThatWon(container, @"text\lower.txt"), Is.EqualTo("local_fr"));
            Assert.That(GetPackThatWon(container, @"text\higher.txt"), Is.EqualTo("data_z"));
            Assert.That(GetPackThatWon(container, @"text\only_english.txt"), Is.EqualTo("data_a"));
        }

        // Two windows can be open in different languages, so they have to share the cache
        [Test]
        public void CreateFromGame_AnotherLanguage_UsesTheSameCache()
        {
            WriteGamePack("local_en.pack", PackFileType.RELEASE, @"text\a.txt", @"text\english.txt");
            WriteGamePack("local_fr.pack", PackFileType.RELEASE, @"text\a.txt");
            var english = CreateLoader().CreateFromGame(PackFileContainerType.Database)!;
            _dialogs.Invocations.Clear();

            _settingsService.CurrentSettings.GameLanguage = GameLanguage.French;
            var french = CreateLoader().CreateFromGame(PackFileContainerType.Database)!;

            _dialogs.Verify(d => d.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            Assert.That(GetPackThatWon(english, @"text\a.txt"), Is.EqualTo("local_en"));
            Assert.That(GetPackThatWon(french, @"text\a.txt"), Is.EqualTo("local_fr"));
            Assert.That(english.GetFileCount(), Is.EqualTo(french.GetFileCount() + 1));
            Assert.That(french.GetAllFiles().Keys, Has.None.EqualTo(@"text\english.txt"));
            Assert.That(french.SearchFiles("a.txt", null).Count(x => x.Path == @"text\a.txt"), Is.EqualTo(1));
        }

        // Another language's pack can be opened beside the game, so it mustn't count as open already
        [TestCase(PackFileContainerType.Database)]
        [TestCase(PackFileContainerType.Normal)]
        public void CreateFromGame_PackOfAnotherLanguage_IsNotASourcePack(PackFileContainerType type)
        {
            WriteGamePack("local_en.pack", PackFileType.RELEASE, @"text\a.txt");
            WriteGamePack("local_fr.pack", PackFileType.RELEASE, @"text\a.txt");

            var container = CreateLoader().CreateFromGame(type)!;

            Assert.That(GetSourcePackNames(container), Does.Contain("local_en.pack"));
            Assert.That(GetSourcePackNames(container), Does.Not.Contain("local_fr.pack"));
        }

        private static List<string> GetSourcePackNames(IPackFileContainer container)
        {
            var sourcePackFilePaths = container is CachedPackFileContainer cached ? cached.SourcePackFilePaths : ((PackFileContainer)container).SourcePackFilePaths;
            return sourcePackFilePaths.Select(path => Path.GetFileName(path)).ToList();
        }

        // The English pack has the higher type and the later name, neither of which may let it replace the chosen language
        [TestCase(PackFileContainerType.Database)]
        [TestCase(PackFileContainerType.Normal)]
        public void CreateFromGame_OtherLanguagesAudio_OnlyAddsFilesTheChosenLanguageDoesNotHave(PackFileContainerType type)
        {
            WriteGamePack("audio_en.pack", PackFileType.PATCH, @"audio\a.wem", @"audio\english.wem");
            WriteGamePack("audio_cn.pack", PackFileType.RELEASE, @"audio\a.wem");
            WriteGamePack("audio_fr.pack", PackFileType.RELEASE, @"audio\a.wem", @"audio\french.wem");
            _settingsService.CurrentSettings.GameLanguage = GameLanguage.SimplifiedChinese;

            var container = CreateLoader().CreateFromGame(type)!;

            Assert.That(GetPackThatWon(container, @"audio\a.wem"), Is.EqualTo("audio_cn"));
            Assert.That(GetPackThatWon(container, @"audio\english.wem"), Is.EqualTo("audio_en"));
            Assert.That(GetPackThatWon(container, @"audio\french.wem"), Is.EqualTo("audio_fr"));
        }

        [Test]
        public void CreateFromGame_GamesOwnLanguageChanges_UsesItsText()
        {
            WriteGamePack("local_en.pack", PackFileType.RELEASE, @"text\a.txt");
            WriteGamePack("local_ge.pack", PackFileType.RELEASE, @"text\a.txt");
            var english = CreateLoader().CreateFromGame(PackFileContainerType.Database)!;

            File.WriteAllText(Path.Combine(_tempGameDir, "language.txt"), "DE");
            var german = CreateLoader().CreateFromGame(PackFileContainerType.Database)!;

            Assert.That(GetPackThatWon(english, @"text\a.txt"), Is.EqualTo("local_en"));
            Assert.That(GetPackThatWon(german, @"text\a.txt"), Is.EqualTo("local_ge"));
        }

        [Test]
        public void IsCaPack_PackOfALanguageThatIsNotLoaded_IsTrue()
        {
            WriteGamePack("local_en.pack", PackFileType.RELEASE, @"text\a.txt");
            WriteGamePack("local_fr.pack", PackFileType.RELEASE, @"text\a.txt");

            Assert.That(CreateLoader().IsCaPack(Path.Combine(_tempGameDir, "local_fr.pack")), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CreateFromPackFile_Editable_OrdinaryPack_StaysEditable(bool hasExtendedHeader)
        {
            var path = WritePack("mymod.pack", (@"variantmeshes\a.wsmodel", "AAAA"));
            if (hasExtendedHeader)
            {
                var bytes = File.ReadAllBytes(path);
                bytes[PackTypeOffset + 1] |= 1;
                File.WriteAllBytes(path, bytes);
            }

            var container = CreateLoader().CreateFromPackFile(PackFileContainerType.Normal, path, false);

            Assert.That(container.IsReadOnly, Is.False);
            _dialogs.Verify(d => d.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void CreateFromPackFile_Editable_DuplicatePaths_OpensReadOnly()
        {
            var path = WritePack("dupes.pack", (@"variantmeshes\a1.wsmodel", "AAAA"), (@"variantmeshes\a2.wsmodel", "BBBB"));

            // Make the second index entry name the same path as the first
            var bytes = File.ReadAllBytes(path);
            var second = System.Text.Encoding.ASCII.GetBytes(@"variantmeshes\a2.wsmodel");
            var at = bytes.AsSpan().IndexOf(second);
            Assert.That(at, Is.GreaterThan(0));
            bytes[at + second.Length - ".wsmodel".Length - 1] = (byte)'1';
            File.WriteAllBytes(path, bytes);

            var container = CreateLoader().CreateFromPackFile(PackFileContainerType.Normal, path, false);

            Assert.That(container.IsReadOnly, Is.True);
            Assert.That(container.GetFileCount(), Is.EqualTo(1));
            _dialogs.Verify(d => d.ShowDialogBox(It.Is<string>(m => m.Contains("more than once")), "Opened read-only"), Times.Once);
        }

        [Test]
        public void CreateFromPackFile_Editable_Pfh6_StaysEditable()
        {
            var path = Path.Combine(_tempGameDir, "movie.pack");
            File.WriteAllBytes(path, Serialization.PackFileSerializerLoaderPfh6Tests.CreatePfh6Pack((@"terrain\map_info.xml", new byte[] { 1, 2, 3 })));

            var container = CreateLoader().CreateFromPackFile(PackFileContainerType.Normal, path, false);

            Assert.That(container.IsReadOnly, Is.False);
            _dialogs.Verify(d => d.ShowDialogBox(It.IsAny<string>(), "Opened read-only"), Times.Never);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LoadPackFromDifferentPfhVersion_ShowsGameMismatch(bool loadAsReadOnly)
        {
            var loader = CreateLoader();
            var activeGame = GameInformationDatabase.GetGameById(Game.Warhammer3);

            loader.CreateFromPackFile(
                PackFileContainerType.Normal,
                PathHelper.GetDataFile("EncryptionTests/pfh4_32_bit_keystream.pack"),
                loadAsReadOnly);

            _dialogs.Verify(d => d.ShowDialogBox(
                It.Is<string>(message => message.Contains($"does not appear to be for the active game in the settings ({activeGame.DisplayName})")),
                "Error"), Times.Once);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LoadEncryptedPackWithDifferentKeystream_ShowsGameMismatch(bool loadAsReadOnly)
        {
            _settingsService.CurrentSettings.ActiveGame = Game.Warhammer;
            var loader = CreateLoader();
            var activeGame = GameInformationDatabase.GetGameById(Game.Warhammer);

            loader.CreateFromPackFile(
                PackFileContainerType.Normal,
                PathHelper.GetDataFile("EncryptionTests/pfh4_32_bit_keystream.pack"),
                loadAsReadOnly);

            _dialogs.Verify(d => d.ShowDialogBox(
                It.Is<string>(message => message.Contains($"does not appear to be for the active game in the settings ({activeGame.DisplayName})")),
                "Error"), Times.Once);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LoadCompatibleEncryptedPack_DoesNotShowGameMismatch(bool loadAsReadOnly)
        {
            _settingsService.CurrentSettings.ActiveGame = Game.Attila;
            var loader = CreateLoader();

            loader.CreateFromPackFile(
                PackFileContainerType.Normal,
                PathHelper.GetDataFile("EncryptionTests/pfh4_32_bit_keystream.pack"),
                loadAsReadOnly);

            _dialogs.Verify(d => d.ShowDialogBox(It.Is<string>(message => message.Contains("does not appear to be for")), "Error"), Times.Never);
        }
    }
}
