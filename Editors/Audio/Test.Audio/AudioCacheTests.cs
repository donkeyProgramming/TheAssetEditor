using System.Text;
using Editors.Audio.Shared.GameInformation.Warhammer3;
using Editors.Audio.Shared.Storage;
using Editors.Audio.Shared.Storage.CacheDatabase;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Settings;
using Shared.GameFormats.Wwise.Enums;

namespace Test.Audio
{
    [TestFixture]
    internal class AudioCacheTests
    {
        private string _tempDir = string.Empty;
        private string _dbFilePath = string.Empty;
        private List<SqliteConnection> _inMemoryKeepAliveConnections = [];

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "AudioCacheTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _dbFilePath = Path.Combine(_tempDir, "test_cache.db");
            _inMemoryKeepAliveConnections = [];
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var connection in _inMemoryKeepAliveConnections)
                connection.Dispose();

            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
        }

        private DbContextOptions<AudioCacheDbContext> CreateTestDbOptions()
        {
            var dbName = "AudioCacheTests_" + Guid.NewGuid().ToString("N");
            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = dbName,
                Mode = SqliteOpenMode.Memory,
                Cache = SqliteCacheMode.Shared
            }.ToString();

            var keepAliveConnection = new SqliteConnection(connectionString);
            keepAliveConnection.Open();
            _inMemoryKeepAliveConnections.Add(keepAliveConnection);

            return new DbContextOptionsBuilder<AudioCacheDbContext>()
                .UseSqlite(connectionString)
                .Options;
        }

        private DbContextOptions<AudioCacheDbContext> CreateFileDbOptions()
        {
            return new DbContextOptionsBuilder<AudioCacheDbContext>()
                .UseSqlite($"Data Source={_dbFilePath};Pooling=False")
                .Options;
        }

        private static void SaveCache(string fingerprint, List<IPackFileContainer> containers, DbContextOptions<AudioCacheDbContext> dbOptions)
        {
            var bnkLoader = new BnkLoader(new Mock<IPackFileService>().Object);
            using var cache = new AudioCache(dbOptions);
            cache.Save(fingerprint, true, containers, bnkLoader, new DatLoader.Result());
        }

        private static AudioCacheHelper CreateAudioCacheHelper()
        {
            var settings = new ApplicationSettingsService(Game.Warhammer3);
            var packFileService = new Mock<IPackFileService>().Object;
            return new AudioCacheHelper(settings, new DatLoader(packFileService, settings), new BnkLoader(packFileService));
        }

        [Test]
        public void RoundTrip_PreservesBnkMetadata()
        {
            var bnk1 = PackFile.CreateFromBytes("bnk1.bnk", CreateBnk(1, 111, 0));
            var bnk2 = PackFile.CreateFromBytes("bnk2.bnk", CreateBnk(2, 222, 0));
            var container = CreateContainer(true, [(@"audio\wwise\bnk1.bnk", bnk1), (@"audio\wwise\bnk2.bnk", bnk2)]);

            var dbOptions = CreateTestDbOptions();
            SaveCache("fingerprint123", [container.Object], dbOptions);
            using var loaded = AudioCache.CreateFromFingerPrint(dbOptions, "fingerprint123");

            Assert.That(loaded, Is.Not.Null);
            var bnks = loaded.GetBnks();
            Assert.That(bnks, Has.Count.EqualTo(2));
            Assert.That(bnks.Single(x => x.Path == @"audio\wwise\bnk1.bnk").LanguageId, Is.EqualTo(111));
            Assert.That(bnks.Single(x => x.Path == @"audio\wwise\bnk2.bnk").LanguageId, Is.EqualTo(222));
            Assert.That(bnks.All(x => x.IsCA), Is.True);
        }

        [Test]
        public void LoadCache_ReturnsCorrectHircData()
        {
            const string BnkPath = @"audio\wwise\test.bnk";
            const uint EventId = 123456;
            var bnk = PackFile.CreateFromBytes("test.bnk", CreateBnk(EventId, 678, 1024));
            var container = CreateContainer(true, [(BnkPath, bnk)]);

            var dbOptions = CreateTestDbOptions();
            SaveCache("fingerprint", [container.Object], dbOptions);
            using var loaded = AudioCache.CreateFromFingerPrint(dbOptions, "fingerprint");

            var resolvedPaths = new HashSet<string>([BnkPath], StringComparer.OrdinalIgnoreCase);
            var hircs = loaded.FindHircs(EventId, resolvedPaths);

            Assert.That(hircs, Has.Count.EqualTo(1));
            var hirc = hircs.Single();
            Assert.That(hirc.Id, Is.EqualTo(EventId));
            Assert.That(hirc.HircType, Is.EqualTo(AkBkHircType.Event));
            Assert.That(hirc.BnkPath, Is.EqualTo(BnkPath));
            Assert.That(hirc.IsCA, Is.True);
            Assert.That(hirc.LanguageId, Is.EqualTo(678));

            var didx = loaded.FindDidx(resolvedPaths);
            Assert.That(didx.Single().Length, Is.EqualTo(1024));
        }

        [Test]
        public void LoadCache_PreservesDistinctBnkPathsAcrossHircs()
        {
            var bnk1 = PackFile.CreateFromBytes("bnk1.bnk", CreateBnk(1, 1, 0));
            var bnk2 = PackFile.CreateFromBytes("bnk2.bnk", CreateBnk(2, 1, 0));
            var container = CreateContainer(true, [(@"audio\wwise\bnk1.bnk", bnk1), (@"audio\wwise\bnk2.bnk", bnk2)]);

            var dbOptions = CreateTestDbOptions();
            SaveCache("fingerprint", [container.Object], dbOptions);
            using var loaded = AudioCache.CreateFromFingerPrint(dbOptions, "fingerprint");

            var resolvedPaths = new HashSet<string>([@"audio\wwise\bnk1.bnk", @"audio\wwise\bnk2.bnk"], StringComparer.OrdinalIgnoreCase);
            var allHircs = loaded.FindAllHircs(resolvedPaths);

            Assert.That(allHircs.Single(x => x.Id == 1).BnkPath, Is.EqualTo(@"audio\wwise\bnk1.bnk"));
            Assert.That(allHircs.Single(x => x.Id == 2).BnkPath, Is.EqualTo(@"audio\wwise\bnk2.bnk"));
        }

        [Test]
        public void FindHircs_BankBatchReturnsOnlyTheRequestedBankWhenIdsAreDuplicated()
        {
            const uint SharedId = 123456;
            const string FirstBnkPath = @"audio\wwise\first.bnk";
            const string SecondBnkPath = @"audio\wwise\second.bnk";
            var firstBnk = PackFile.CreateFromBytes("first.bnk", CreateBnk(SharedId, 1, 0));
            var secondBnk = PackFile.CreateFromBytes("second.bnk", CreateBnk(SharedId, 1, 0));
            var container = CreateContainer(true, [(FirstBnkPath, firstBnk), (SecondBnkPath, secondBnk)]);

            var dbOptions = CreateTestDbOptions();
            SaveCache("fingerprint", [container.Object], dbOptions);
            using var loaded = AudioCache.CreateFromFingerPrint(dbOptions, "fingerprint");
            var resolvedPaths = new HashSet<string>([FirstBnkPath, SecondBnkPath], StringComparer.OrdinalIgnoreCase);

            var results = loaded.FindHircs([SharedId], SecondBnkPath, resolvedPaths);

            Assert.That(results, Has.Count.EqualTo(1));
            Assert.That(results[0].BnkPath, Is.EqualTo(SecondBnkPath));
        }

        [Test]
        public void FindHircs_ReturnsAmbiguousCandidatesInStableBnkPathOrder()
        {
            const uint SharedId = 123456;
            const string FirstBnkPath = @"audio\wwise\a-first.bnk";
            const string SecondBnkPath = @"audio\wwise\z-second.bnk";
            var firstBnk = PackFile.CreateFromBytes("a-first.bnk", CreateBnk(SharedId, 1, 0));
            var secondBnk = PackFile.CreateFromBytes("z-second.bnk", CreateBnk(SharedId, 1, 0));
            var container = CreateContainer(true, [(SecondBnkPath, secondBnk), (FirstBnkPath, firstBnk)]);

            var dbOptions = CreateTestDbOptions();
            SaveCache("fingerprint", [container.Object], dbOptions);
            using var loaded = AudioCache.CreateFromFingerPrint(dbOptions, "fingerprint");
            var resolvedPaths = new HashSet<string>([SecondBnkPath, FirstBnkPath], StringComparer.OrdinalIgnoreCase);

            var results = loaded.FindHircs(SharedId, resolvedPaths);

            Assert.That(results.Select(result => result.BnkPath), Is.EqualTo(new[] { FirstBnkPath, SecondBnkPath }));
        }

        [Test]
        public void FindHircs_CollectionLookupSupportsFullUIntIdRange()
        {
            const string BnkPath = @"audio\wwise\maximum-id.bnk";
            var bnk = PackFile.CreateFromBytes("maximum-id.bnk", CreateBnk(uint.MaxValue, 1, 0));
            var container = CreateContainer(true, [(BnkPath, bnk)]);

            var dbOptions = CreateTestDbOptions();
            SaveCache("fingerprint", [container.Object], dbOptions);
            using var loaded = AudioCache.CreateFromFingerPrint(dbOptions, "fingerprint");
            var resolvedPaths = new HashSet<string>([BnkPath], StringComparer.OrdinalIgnoreCase);

            var results = loaded.FindHircs([uint.MaxValue], resolvedPaths);

            Assert.That(results, Has.Count.EqualTo(1));
            Assert.That(results[0].Id, Is.EqualTo(uint.MaxValue));
        }

        [Test]
        public void LoadCache_ReturnsNullForMissingFile()
        {
            var result = AudioCache.CreateFromFingerPrint(Path.Combine(_tempDir, "nonexistent.db"), "fingerprint");
            Assert.That(result, Is.Null);
        }

        [Test]
        public void LoadCache_ReturnsNullForWrongFingerprint()
        {
            var container = CreateContainer(true, []);
            var dbOptions = CreateTestDbOptions();
            SaveCache("correctFingerprint", [container.Object], dbOptions);

            var result = AudioCache.CreateFromFingerPrint(dbOptions, "wrongFingerprint");
            Assert.That(result, Is.Null);
        }

        [Test]
        public void ComputeFingerprint_DeterministicForSameInputs()
        {
            var bnk = PackFile.CreateFromBytes("test.bnk", CreateBnk(1, 1, 0));
            var container = CreateContainer(true, [(@"audio\wwise\test.bnk", bnk)]);
            var helper = CreateAudioCacheHelper();

            var firstFingerprint = helper.ComputeFingerprint([container.Object], "game files");
            var secondFingerprint = helper.ComputeFingerprint([container.Object], "game files");

            Assert.That(firstFingerprint, Is.EqualTo(secondFingerprint));
        }

        [Test]
        public void ComputeFingerprint_ChangesWhenFileChanges()
        {
            var helper = CreateAudioCacheHelper();
            var bnk = PackFile.CreateFromBytes("test.bnk", CreateBnk(1, 1, 0));
            var container = CreateContainer(true, [(@"audio\wwise\test.bnk", bnk)]);
            var fingerprintBeforeChange = helper.ComputeFingerprint([container.Object], "game files");

            var modifiedBnk = PackFile.CreateFromBytes("test.bnk", CreateBnk(2, 1, 0));
            var modifiedContainer = CreateContainer(true, [(@"audio\wwise\test.bnk", modifiedBnk)]);
            var fingerprintAfterChange = helper.ComputeFingerprint([modifiedContainer.Object], "game files");

            Assert.That(fingerprintBeforeChange, Is.Not.EqualTo(fingerprintAfterChange));
        }

        [Test]
        public void ComputeFingerprint_FileEnumerationOrderIndependent()
        {
            var bnk1 = PackFile.CreateFromBytes("bnk1.bnk", CreateBnk(1, 1, 0));
            var bnk2 = PackFile.CreateFromBytes("bnk2.bnk", CreateBnk(2, 1, 0));
            var containerForward = CreateContainer(true, [(@"audio\wwise\bnk1.bnk", bnk1), (@"audio\wwise\bnk2.bnk", bnk2)]);
            var containerReversed = CreateContainer(true, [(@"audio\wwise\bnk2.bnk", bnk2), (@"audio\wwise\bnk1.bnk", bnk1)]);
            var helper = CreateAudioCacheHelper();

            var forwardFingerprint = helper.ComputeFingerprint([containerForward.Object], "game files");
            var reversedFingerprint = helper.ComputeFingerprint([containerReversed.Object], "game files");

            Assert.That(forwardFingerprint, Is.EqualTo(reversedFingerprint));
        }

        [Test]
        public void Save_RecreatesHircAndDidxIndexesAfterBulkInsert()
        {
            var bnk = PackFile.CreateFromBytes("bnk1.bnk", CreateBnk(1, 111, 0));
            var container = CreateContainer(true, [(@"audio\wwise\bnk1.bnk", bnk)]);
            var dbOptions = CreateFileDbOptions();

            using (var expected = new AudioCacheDbContext(dbOptions))
                expected.Database.EnsureCreated();
            var expectedIndexes = ReadIndexNames(_dbFilePath);
            SqliteConnection.ClearAllPools();
            File.Delete(_dbFilePath);

            SaveCache("fingerprint123", [container.Object], dbOptions);

            Assert.That(expectedIndexes, Has.Some.StartsWith("IX_Hircs_"));
            Assert.That(expectedIndexes, Has.Some.StartsWith("IX_Didx_"));
            Assert.That(ReadIndexNames(_dbFilePath), Is.EquivalentTo(expectedIndexes));
        }

        private static List<string> ReadIndexNames(string dbFilePath)
        {
            using var connection = new SqliteConnection($"Data Source={dbFilePath};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'index' AND sql IS NOT NULL";
            using var reader = command.ExecuteReader();
            var names = new List<string>();
            while (reader.Read())
                names.Add(reader.GetString(0));
            return names;
        }

        [Test]
        public void ComputeFingerprint_IgnoresFilesWhoseExtensionOnlyContainsDat()
        {
            // The real containers match extensions as substrings, so ".dat" also returns terrain ".data" files.
            static IPackFileContainer CreateSubstringMatchingContainer(bool includeHeightMap)
            {
                var files = new List<(string Path, PackFile File)> { (@"audio\wwise\test.bnk", PackFile.CreateFromBytes("test.bnk", CreateBnk(1, 1, 0))) };
                if (includeHeightMap)
                    files.Add((@"terrain\tiles\battle\tile\hf_height_map.data", PackFile.CreateFromBytes("hf_height_map.data", [1, 2, 3, 4])));

                var container = new Mock<IPackFileContainer>();
                container.SetupGet(x => x.IsCaPackFile).Returns(true);
                container.SetupGet(x => x.ContainerType).Returns(PackFileContainerType.Normal);
                container
                    .Setup(x => x.SearchFiles(It.IsAny<string?>(), It.IsAny<IReadOnlyList<string>?>()))
                    .Returns((string? _, IReadOnlyList<string>? extensions) => files
                        .Where(x => extensions == null || extensions.Any(extension => x.File.Name.Contains(extension, StringComparison.OrdinalIgnoreCase)))
                        .ToList());
                return container.Object;
            }

            var helper = CreateAudioCacheHelper();
            var withoutHeightMap = helper.ComputeFingerprint([CreateSubstringMatchingContainer(false)], "game files");
            var withHeightMap = helper.ComputeFingerprint([CreateSubstringMatchingContainer(true)], "game files");

            Assert.That(withHeightMap, Is.EqualTo(withoutHeightMap));
            Assert.That(AudioCacheHelper.FindAudioDataFiles(CreateSubstringMatchingContainer(true)).Select(x => x.Path), Is.EqualTo(new[] { @"audio\wwise\test.bnk" }));
        }

        private static IEnumerable<Game> SupportedGames() => GameInformationDatabase.Games.Keys;

        [TestCaseSource(nameof(SupportedGames))]
        public void ComputeFingerprint_MissingBackingFile(Game game)
        {
            var packParent = new PackedFileSourceParent { FilePath = Path.Combine(_tempDir, "missing.pack"), Game = game };
            var bnk = new PackFile("missing.bnk", new PackedFileSource(packParent, 0, 100, false, false, CompressionFormat.None, 0));
            var container = CreateContainer(true, [(@"audio\wwise\missing.bnk", bnk)]);

            var helper = CreateAudioCacheHelper();
            var whileMissing = helper.ComputeFingerprint([container.Object], "game files");
            File.WriteAllBytes(packParent.FilePath, new byte[100]);
            var onceThere = helper.ComputeFingerprint([container.Object], "game files");

            // A missing pack doesn't stop the fingerprint, and the pack turning up changes it, so the cache is rebuilt
            Assert.That(whileMissing, Is.Not.Null.And.Not.Empty);
            Assert.That(onceThere, Is.Not.EqualTo(whileMissing));
        }

        [Test]
        public void GetCacheFilePath_SanitizesInvalidChars()
        {
            var path = CreateAudioCacheHelper().GetCacheFilePath("Game:Name/With<Bad>Chars", "abc123");
            var fileName = Path.GetFileName(path);

            Assert.That(fileName.IndexOfAny(Path.GetInvalidFileNameChars()), Is.EqualTo(-1));
            Assert.That(path.EndsWith(".db"), Is.True);
        }

        [Test]
        public void RoundTrip_FullCycle()
        {
            const string BnkPath = @"audio\wwise\test.bnk";
            const uint EventId = 999;
            var bnk = PackFile.CreateFromBytes("test.bnk", CreateBnk(EventId, 1, 2048));
            var container = CreateContainer(true, [(BnkPath, bnk)]);

            var dbOptions = CreateTestDbOptions();
            SaveCache("fingerprint", [container.Object], dbOptions);
            using var restored = AudioCache.CreateFromFingerPrint(dbOptions, "fingerprint");

            Assert.That(restored, Is.Not.Null);
            var resolvedPaths = new HashSet<string>([BnkPath], StringComparer.OrdinalIgnoreCase);

            Assert.Multiple(() =>
            {
                Assert.That(restored.GetBnks(), Has.Count.EqualTo(1));
                Assert.That(restored.FindHircs(EventId, resolvedPaths), Has.Count.EqualTo(1));
                Assert.That(restored.FindAllHircs(resolvedPaths), Has.Count.EqualTo(1));
                Assert.That(restored.FindDidx(resolvedPaths).Single().Length, Is.EqualTo(2048));
                Assert.That(restored.FindHircIds(1, true, resolvedPaths), Does.Contain(EventId));
            });
        }

        [Test]
        public void SaveAndLoadCache_ReturnsQueryableCache()
        {
            const string bnkPath = @"audio\wwise\test.bnk";
            const uint eventId = 555;
            var bnk = PackFile.CreateFromBytes("test.bnk", CreateBnk(eventId, 1, 0));
            var container = CreateContainer(true, [(bnkPath, bnk)]);
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetActiveGamePackFileContainers()).Returns([container.Object]);
            var settings = new ApplicationSettingsService(Game.Warhammer3);
            var helper = new AudioCacheHelper(settings, new DatLoader(packFileService.Object, settings), new BnkLoader(packFileService.Object));
            var source = new AudioCacheSource(_dbFilePath, "fingerprint", true, [container.Object], [container.Object]);

            using var cache = helper.SaveAndLoadCache(source);

            Assert.That(File.Exists(_dbFilePath), Is.True);
            Assert.That(cache.FindHircs(eventId, new HashSet<string>([bnkPath], StringComparer.OrdinalIgnoreCase)), Has.Count.EqualTo(1));
        }

        [Test]
        public void LoadOrBuildCache_ConcurrentCallersShareOneBuild()
        {
            // The startup prebuild runs on a background thread while an audio editor may ask for the same cache.
            // A build reads the .bnk and loading a built cache doesn't, so counting reads counts the builds.
            const string bnkPath = @"audio\wwise\test.bnk";
            const uint eventId = 555;
            var bnkSource = new CountingSource(CreateBnk(eventId, 1, 0));
            var bnk = new PackFile("test.bnk", bnkSource);
            var container = CreateContainer(true, [(bnkPath, bnk)]);
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetActiveGamePackFileContainers()).Returns([container.Object]);
            var settings = new ApplicationSettingsService(Game.Warhammer3);
            var helper = new AudioCacheHelper(settings, new DatLoader(packFileService.Object, settings), new BnkLoader(packFileService.Object));
            var resolvedBnkPaths = new HashSet<string>([bnkPath], StringComparer.OrdinalIgnoreCase);

            var oneBuild = new AudioCacheSource(Path.Combine(_tempDir, "one_build.db"), "fingerprint", true, [container.Object], [container.Object]);
            helper.LoadOrBuildCache(oneBuild).Dispose();
            var readsPerBuild = bnkSource.Reads;
            Assert.That(readsPerBuild, Is.GreaterThan(0), "a build should read the .bnk");
            bnkSource.Reads = 0;

            var source = new AudioCacheSource(_dbFilePath, "fingerprint", true, [container.Object], [container.Object]);
            var tasks = Enumerable.Range(0, 4)
                .Select(_ => Task.Run(() => helper.LoadOrBuildCache(source)))
                .ToList();
            var caches = tasks.Select(task => task.GetAwaiter().GetResult()).ToList();

            try
            {
                Assert.That(bnkSource.Reads, Is.EqualTo(readsPerBuild), "the callers should share one build");
                foreach (var cache in caches)
                    Assert.That(cache.FindHircs(eventId, resolvedBnkPaths), Has.Count.EqualTo(1));
            }
            finally
            {
                foreach (var cache in caches)
                    cache.Dispose();
            }
        }

        [Test]
        public void TryLoadFromCache_ReturnsCacheWhenValid()
        {
            var container = CreateContainer(true, []);
            var dbOptions = CreateFileDbOptions();
            SaveCache("fingerprint", [container.Object], dbOptions);

            using var result = CreateAudioCacheHelper().TryLoadFromCache(_dbFilePath, "fingerprint");

            Assert.That(result, Is.Not.Null);
        }

        [Test]
        public void TryLoadFromCache_ReturnsNullForMissingFile()
        {
            var result = CreateAudioCacheHelper().TryLoadFromCache(Path.Combine(_tempDir, "does_not_exist.db"), "fingerprint");
            Assert.That(result, Is.Null);
        }

        [Test]
        public void TryLoadFromCache_ReturnsNullForCorruptFile()
        {
            File.WriteAllBytes(_dbFilePath, [0xFF, 0xFE, 0x00, 0x01]);
            var result = CreateAudioCacheHelper().TryLoadFromCache(_dbFilePath, "fingerprint");
            Assert.That(result, Is.Null);
        }

        [Test]
        public void SaveCache_PreservesIsCAFlag()
        {
            var vanillaBnk = PackFile.CreateFromBytes("vanilla.bnk", CreateBnk(1, 1, 0));
            var moddedBnk = PackFile.CreateFromBytes("modded.bnk", CreateBnk(2, 1, 0));
            var vanillaContainer = CreateContainer(true, [(@"audio\wwise\vanilla.bnk", vanillaBnk)]);
            var moddedContainer = CreateContainer(false, [(@"audio\wwise\modded.bnk", moddedBnk)]);

            var dbOptions = CreateTestDbOptions();
            SaveCache("fingerprint", [vanillaContainer.Object, moddedContainer.Object], dbOptions);
            using var loaded = AudioCache.CreateFromFingerPrint(dbOptions, "fingerprint");

            var bnks = loaded.GetBnks();
            Assert.That(bnks.Single(x => x.Path.Contains("vanilla")).IsCA, Is.True);
            Assert.That(bnks.Single(x => x.Path.Contains("modded")).IsCA, Is.False);
        }

        [Test]
        public void SaveCache_NoBnks_RoundTrips()
        {
            var container = CreateContainer(true, []);
            var dbOptions = CreateTestDbOptions();
            SaveCache("fingerprint", [container.Object], dbOptions);
            using var loaded = AudioCache.CreateFromFingerPrint(dbOptions, "fingerprint");

            Assert.That(loaded, Is.Not.Null);
            Assert.That(loaded.GetBnks(), Is.Empty);
        }

        [Test]
        public void SaveCache_OverwritesExistingCache()
        {
            var dbOptions = CreateFileDbOptions();

            var bnk1 = PackFile.CreateFromBytes("bnk1.bnk", CreateBnk(1, 1, 0));
            var container1 = CreateContainer(true, [(@"audio\wwise\bnk1.bnk", bnk1)]);
            SaveCache("firstFingerprint", [container1.Object], dbOptions);

            var bnk2 = PackFile.CreateFromBytes("bnk2.bnk", CreateBnk(2, 1, 0));
            var container2 = CreateContainer(true, [(@"audio\wwise\bnk2.bnk", bnk2)]);
            SaveCache("secondFingerprint", [container2.Object], dbOptions);

            var oldResult = AudioCache.CreateFromFingerPrint(dbOptions, "firstFingerprint");
            Assert.That(oldResult, Is.Null);

            using var newResult = AudioCache.CreateFromFingerPrint(dbOptions, "secondFingerprint");
            Assert.That(newResult, Is.Not.Null);
            Assert.That(newResult.GetBnks().Single().Path, Is.EqualTo(@"audio\wwise\bnk2.bnk"));
        }

        [Test]
        public void SaveCache_IncludesInMemoryBackedBnks()
        {
            // Freshly generated bnks are MemorySource-backed until saved to disk, so unlike the packfile cache these must still be indexable.
            var bnk = new PackFile("generated.bnk", new MemorySource(CreateBnk(1, 1, 0)));
            var container = CreateContainer(false, [(@"audio\wwise\generated.bnk", bnk)]);

            var dbOptions = CreateTestDbOptions();
            SaveCache("fingerprint", [container.Object], dbOptions);
            using var loaded = AudioCache.CreateFromFingerPrint(dbOptions, "fingerprint");

            Assert.That(loaded.GetBnks(), Has.Count.EqualTo(1));
        }

        [Test]
        public void MergeDatData_AppendsLayerDataAndLetsProjectNamesOverrideGameNames()
        {
            var gameData = new CachedAudioDatData
            {
                NameById = new Dictionary<uint, string> { [1] = "game", [2] = "game-only" },
                StateGroupsByDialogueEvent = new Dictionary<string, List<string>> { ["event"] = ["game-group"] },
                StatesByStateGroup = new Dictionary<string, List<string>> { ["group"] = ["game-state"] }
            };
            var projectData = new CachedAudioDatData
            {
                NameById = new Dictionary<uint, string> { [1] = "project", [3] = "project-only" },
                StateGroupsByDialogueEvent = new Dictionary<string, List<string>> { ["event"] = ["project-group"] },
                StatesByStateGroup = new Dictionary<string, List<string>> { ["group"] = ["project-state"] }
            };

            var result = AudioRepository.MergeDatData([gameData, projectData]);

            Assert.Multiple(() =>
            {
                Assert.That(result.NameById[1], Is.EqualTo("project"));
                Assert.That(result.NameById[2], Is.EqualTo("game-only"));
                Assert.That(result.NameById[3], Is.EqualTo("project-only"));
                Assert.That(result.StateGroupsByDialogueEvent["event"], Is.EqualTo(new[] { "game-group", "project-group" }));
                Assert.That(result.StatesByStateGroup["group"], Is.EqualTo(new[] { "game-state", "project-state" }));
            });
        }

        [Test]
        public void CreateCacheSources_ProjectCacheUsesOnlyProjectContainers()
        {
            var gameContainer = CreateContainer(true, []);
            gameContainer.SetupGet(x => x.Name).Returns("game");
            var projectBnk = PackFile.CreateFromBytes("project.bnk", CreateBnk(1, 1, 0));
            var projectContainer = CreateContainer(false, [(@"audio\wwise\project.bnk", projectBnk)]);
            projectContainer.SetupGet(x => x.Name).Returns("project");

            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetActiveGamePackFileContainers()).Returns([gameContainer.Object, projectContainer.Object]);
            packFileService.Setup(x => x.GetActiveContainer()).Returns(projectContainer.Object);

            var settings = new ApplicationSettingsService(Game.Warhammer3);
            var bnkLoader = new BnkLoader(packFileService.Object);
            var cacheHelper = new AudioCacheHelper(settings, new DatLoader(packFileService.Object, settings), bnkLoader);
            var eventHub = new Mock<IEventHub>();
            var repository = new AudioRepository(settings, packFileService.Object, cacheHelper, bnkLoader, eventHub.Object);

            var sources = repository.CreateCacheSources();

            Assert.Multiple(() =>
            {
                Assert.That(sources, Has.Count.EqualTo(2));
                Assert.That(sources[1].BnkContainers, Is.EqualTo(new[] { projectContainer.Object }));
                Assert.That(sources[1].DatContainers, Is.EqualTo(new[] { projectContainer.Object }));
                Assert.That(sources[1].Fingerprint, Is.EqualTo(cacheHelper.ComputeFingerprint([projectContainer.Object], "project files")));
            });
        }

        [TestCase(GameLanguage.French, Wh3Language.FrenchFrance)]
        [TestCase(GameLanguage.SameAsGame, Wh3Language.Chinese)]
        [TestCase(GameLanguage.English, Wh3Language.EnglishUK)]
        [TestCase(GameLanguage.Spanish, Wh3Language.SpanishSpain)]
        // Its audio isn't installed, so the game's own language is used
        [TestCase(GameLanguage.German, Wh3Language.Chinese)]
        public void GetGameLanguage_IsTheOneTheGameWasLoadedIn(GameLanguage setting, Wh3Language expected)
        {
            foreach (var packName in new[] { "audio_en.pack", "audio_fr.pack", "audio_cn.pack", "audio_sp.pack" })
                File.WriteAllText(Path.Combine(_tempDir, packName), "");
            File.WriteAllText(Path.Combine(_tempDir, "language.txt"), "CN");

            Assert.That(GetGameLanguage(setting, _tempDir), Is.EqualTo(expected));
        }

        [Test]
        public void GetGameLanguage_IsEnglishWithoutAGameFolder()
        {
            Assert.That(GetGameLanguage(GameLanguage.French, Path.Combine(_tempDir, "missing")), Is.EqualTo(Wh3Language.EnglishUK));
        }

        private static Wh3Language GetGameLanguage(GameLanguage setting, string gameDataFolder)
        {
            var settings = new ApplicationSettingsService(Game.Warhammer3);
            settings.CurrentSettings.GameLanguage = setting;
            settings.CurrentSettings.GameDirectories.RemoveAll(x => x.Game == Game.Warhammer3);
            settings.CurrentSettings.GameDirectories.Add(new ApplicationSettings.GamePathPair(Game.Warhammer3, gameDataFolder));
            return Wh3LanguageInformation.GetGameLanguage(settings);
        }

        // The Chinese folder comes first, but only a bank in the referring bank's language or one for every language is right
        [TestCase(@"audio\wwise\french(france)\events.bnk", 1u, @"audio\wwise\french(france)\sounds.bnk")]
        [TestCase(@"audio\wwise\english(uk)\events.bnk", 1u, @"audio\wwise\english(uk)\sounds.bnk")]
        [TestCase(@"audio\wwise\french(france)\events.bnk", 2u, @"audio\wwise\global.bnk")]
        [TestCase(@"audio\wwise\french(france)\events.bnk", 3u, @"audio\wwise\chinese\only_chinese.bnk")]
        public void ResolveHircReferences_PrefersTheReferringBanksLanguage(string referringBnkPath, uint hircId, string expectedBnkPath)
        {
            using var repository = CreateLoadedRepository(
            [
                (@"audio\wwise\chinese\sounds.bnk", 1),
                (@"audio\wwise\english(uk)\sounds.bnk", 1),
                (@"audio\wwise\french(france)\sounds.bnk", 1),
                (@"audio\wwise\chinese\shared.bnk", 2),
                (@"audio\wwise\global.bnk", 2),
                (@"audio\wwise\chinese\only_chinese.bnk", 3)
            ],
            Wh3LanguageInformation.GetAllLanguages());
            var request = new HircReferenceRequest(hircId, referringBnkPath);

            Assert.That(repository.ResolveHircReferences([request])[request].BnkFilePath, Is.EqualTo(expectedBnkPath));

            // Once every object has been read, they are chosen from without asking the cache
            repository.Clear();
            repository.Load(Wh3LanguageInformation.GetAllLanguages());
            Assert.That(repository.HircsById, Has.Count.EqualTo(3));
            Assert.That(repository.ResolveHircReferences([request])[request].BnkFilePath, Is.EqualTo(expectedBnkPath));
        }

        [Test]
        public void Load_ReplacesTheLanguagesLoadedBeforeAndAlwaysIncludesSfx()
        {
            const uint EnglishId = 1;
            const uint FrenchId = 2;
            const uint SfxId = 3;
            using var repository = CreateLoadedRepository(
            [
                (@"audio\wwise\english(uk)\voice.bnk", EnglishId),
                (@"audio\wwise\french(france)\voice.bnk", FrenchId),
                (@"audio\wwise\global.bnk", SfxId)
            ],
            ["english(uk)"]);
            Assert.That(repository.HircsById.Keys, Is.EquivalentTo(new[] { EnglishId, SfxId }));

            repository.Load(["french(france)"]);
            Assert.That(repository.HircsById.Keys, Is.EquivalentTo(new[] { FrenchId, SfxId }));

            repository.Load(["english(uk)", "french(france)"]);
            Assert.That(repository.HircsById.Keys, Is.EquivalentTo(new[] { EnglishId, FrenchId, SfxId }));

            repository.Load([]);
            Assert.That(repository.HircsById.Keys, Is.EquivalentTo(new[] { SfxId }));
        }

        private AudioRepository CreateLoadedRepository(List<(string BnkPath, uint HircId)> bnks, List<string> languages)
        {
            var files = bnks.Select(x => (x.BnkPath, PackFile.CreateFromBytes(Path.GetFileName(x.BnkPath), CreateBnk(x.HircId, 1, 0)))).ToList();
            var container = CreateContainer(true, files);
            container.SetupGet(x => x.Name).Returns("game");
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetActiveGamePackFileContainers()).Returns([container.Object]);
            foreach (var (bnkPath, file) in files)
                packFileService.Setup(x => x.FindFile(bnkPath, It.IsAny<IPackFileContainer>())).Returns(file);

            var settings = new ApplicationSettingsService(Game.Warhammer3);
            var bnkLoader = new BnkLoader(packFileService.Object);
            var cacheHelper = new TemporaryCacheHelper(settings, new DatLoader(packFileService.Object, settings), bnkLoader, _dbFilePath);
            var repository = new AudioRepository(settings, packFileService.Object, cacheHelper, bnkLoader, new Mock<IEventHub>().Object);
            repository.Load(languages);
            return repository;
        }

        private static Mock<IPackFileContainer> CreateContainer(bool isCa, List<(string Path, PackFile File)> files)
        {
            var container = new Mock<IPackFileContainer>();
            container.SetupGet(x => x.IsCaPackFile).Returns(isCa);
            container.SetupGet(x => x.ContainerType).Returns(PackFileContainerType.Normal);
            container
                .Setup(
                    x => x.SearchFiles(
                        It.IsAny<string?>(),
                        It.IsAny<IReadOnlyList<string>?>()))
                .Returns(
                    (string? _, IReadOnlyList<string>? extensions) =>
                        files
                            .Where(
                                x => extensions == null
                                    || extensions.Contains(
                                        Path.GetExtension(x.Path),
                                        StringComparer.OrdinalIgnoreCase))
                            .ToList());
            return container;
        }

        private static byte[] CreateBnk(uint eventId, uint languageId, int embeddedMediaSize, bool includeHirc = true)
        {
            using var bnk = new MemoryStream();

            using (var header = new MemoryStream())
            using (var writer = new BinaryWriter(header, Encoding.UTF8, true))
            {
                writer.Write(0x80000000u | 136);    // bank generator version: 136, WH3's, with the high bit Wwise sets
                writer.Write((uint)55);             // sound bank id, any
                writer.Write(languageId);
                writer.Write((uint)0);              // alignment / feedback flags
                writer.Write((uint)999);            // project id, any
                WriteChunk(bnk, "BKHD", header.ToArray());
            }

            if (includeHirc)
            {
                using var hirc = new MemoryStream();
                using var writer = new BinaryWriter(hirc, Encoding.UTF8, true);
                writer.Write((uint)1);
                writer.Write((byte)AkBkHircType.Event);
                writer.Write((uint)5);
                writer.Write(eventId);
                writer.Write((byte)0);
                WriteChunk(bnk, "HIRC", hirc.ToArray());
            }

            if (embeddedMediaSize > 0)
            {
                using var didx = new MemoryStream();
                using (var writer = new BinaryWriter(didx, Encoding.UTF8, true))
                {
                    writer.Write((uint)987);
                    writer.Write((uint)0);
                    writer.Write((uint)embeddedMediaSize);
                }
                WriteChunk(bnk, "DIDX", didx.ToArray());
                WriteChunk(bnk, "DATA", new byte[embeddedMediaSize]);
            }

            return bnk.ToArray();
        }

        private static void WriteChunk(Stream output, string tag, byte[] payload)
        {
            output.Write(Encoding.ASCII.GetBytes(tag));
            using var writer = new BinaryWriter(output, Encoding.UTF8, true);
            writer.Write((uint)payload.Length);
            output.Write(payload);
        }

        // Keeps the cache out of the user's own cache folder
        private sealed class TemporaryCacheHelper(ApplicationSettingsService settings, DatLoader datLoader, BnkLoader bnkLoader, string cacheFilePath)
            : AudioCacheHelper(settings, datLoader, bnkLoader), IAudioCacheHelper
        {
            string IAudioCacheHelper.GetCacheFilePath(string label, string fingerprint) => cacheFilePath;
        }

        // Counts how often the file is read
        private sealed class CountingSource(byte[] data) : IDataSource
        {
            private int _reads;
            public int Reads { get => _reads; set => _reads = value; }

            public long Size => data.Length;
            public CompressionFormat CompressionFormat => CompressionFormat.None;
            public byte[] ReadData() { Interlocked.Increment(ref _reads); return (byte[])data.Clone(); }
            public byte[] PeekData(int size) { Interlocked.Increment(ref _reads); return data.Take(size).ToArray(); }
            public Shared.ByteParsing.ByteChunk ReadDataAsChunk() => new(ReadData());
        }
    }
}
