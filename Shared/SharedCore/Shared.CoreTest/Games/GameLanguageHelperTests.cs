using Shared.Core.Games;

namespace Shared.CoreTest.Games
{
    internal class GameLanguageHelperTests
    {
        private string _gameDataFolder;
        private List<string> _packFilePaths;

        [SetUp]
        public void Setup()
        {
            _gameDataFolder = Path.Combine(Path.GetTempPath(), "AE_GameLanguageHelperTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_gameDataFolder);
            _packFilePaths = [];
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_gameDataFolder, true);

        private void AddPacks(params string[] packNames)
        {
            foreach (var packName in packNames)
            {
                var path = Path.Combine(_gameDataFolder, packName + ".pack");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "");
                _packFilePaths.Add(path);
            }
        }

        private GameLanguageHelper CreateHelper(GameLanguage gameLanguage) => new(gameLanguage, _gameDataFolder, _packFilePaths);

        private string GetPackName(string path) => Path.ChangeExtension(Path.GetRelativePath(_gameDataFolder, path), null);

        private string[] GetLoadedPacks(GameLanguage gameLanguage)
        {
            var helper = CreateHelper(gameLanguage);
            return _packFilePaths.Where(helper.ShouldLoad).Select(GetPackName).ToArray();
        }

        [TestCase("EN", GameLanguage.English)]
        [TestCase("fr\r\n", GameLanguage.French)]
        [TestCase("DE", GameLanguage.German)]
        [TestCase("ES", GameLanguage.Spanish)]
        [TestCase("PL", GameLanguage.Polish)]
        [TestCase("PO", GameLanguage.Polish)]
        [TestCase("CN", GameLanguage.SimplifiedChinese)]
        [TestCase("ZH", GameLanguage.TraditionalChinese)]
        [TestCase("nonsense", GameLanguage.English)]
        [TestCase("", GameLanguage.English)]
        [TestCase(null, GameLanguage.English)]
        public void SameAsGame_UsesTheLanguageFile(string? languageFileContent, GameLanguage expected)
        {
            AddPacks("local_en", "local_fr", "local_ge", "local_sp", "local_pl", "local_cn", "local_zh");
            if (languageFileContent != null)
                File.WriteAllText(Path.Combine(_gameDataFolder, "language.txt"), languageFileContent);

            Assert.That(CreateHelper(GameLanguage.SameAsGame).TextLanguage, Is.EqualTo(expected));
        }

        [Test]
        public void ALanguage_LoadsItsTextAllAudioAndPacksForNoLanguage()
        {
            AddPacks("data", "audio_base", "audio_base_br", "audio_m", "LOCAL_EN", "local_en_bl", "local_fr", "Local_FR_bl", "audio_en_bnk", "audio_fr", "audio_ge_bnk");

            Assert.That(GetLoadedPacks(GameLanguage.French), Is.EqualTo(new[] { "data", "audio_base", "audio_base_br", "audio_m", "local_fr", "Local_FR_bl", "audio_en_bnk", "audio_fr", "audio_ge_bnk" }));
        }

        // WARHAMMER II as installed in English has French audio for one DLC but no French text
        [Test]
        public void ALanguageWithAudioButNoText_KeepsTheGamesOwnText()
        {
            AddPacks("local_en", "audio_en", "audio_fr_br", "audio_ge_br");

            Assert.That(GetLoadedPacks(GameLanguage.French), Is.EqualTo(new[] { "local_en", "audio_en", "audio_fr_br", "audio_ge_br" }));
            Assert.That(CreateHelper(GameLanguage.French).AudioLanguage, Is.EqualTo(GameLanguage.French));
        }

        [Test]
        public void ALanguageTheGameDoesNotHave_UsesTheGamesOwn()
        {
            AddPacks("local_en", "local_ge");
            File.WriteAllText(Path.Combine(_gameDataFolder, "language.txt"), "DE");

            Assert.That(GetLoadedPacks(GameLanguage.Korean), Is.EqualTo(new[] { "local_ge" }));
        }

        [Test]
        public void ALanguageWhosePacksAreListedButNotInstalled_UsesTheGamesOwn()
        {
            AddPacks("local_en");
            _packFilePaths.Add(Path.Combine(_gameDataFolder, "local_fr.pack"));

            Assert.That(CreateHelper(GameLanguage.French).TextLanguage, Is.EqualTo(GameLanguage.English));
        }

        [Test]
        public void EnglishAudio_IsAnotherLanguages_OnlyWhenTheAudioIsNotEnglish()
        {
            AddPacks("data", "local_en", "local_ge", "audio_en", "audio_ge");

            Assert.That(CreateHelper(GameLanguage.English).IsForAnotherLanguage(_packFilePaths[3]), Is.False);
            Assert.That(CreateHelper(GameLanguage.German).IsForAnotherLanguage(_packFilePaths[3]), Is.True);
        }

        // Fruit of the Dragon's packs, whose names don't always say which language they are for
        [Test]
        public void AFolderForEachLanguage_LoadsTheLanguagesTextAndAllAudio()
        {
            AddPacks("audio_base", @"languages\en\text\local", @"languages\en\voice\audio_wem_en", @"languages\de\text\local", @"languages\ja\text\local", @"languages\ja\voice\audio_wem_ja");

            Assert.That(GetLoadedPacks(GameLanguage.SameAsGame), Is.EqualTo(new[] { "audio_base", @"languages\en\text\local", @"languages\en\voice\audio_wem_en", @"languages\ja\voice\audio_wem_ja" }));
            Assert.That(GetLoadedPacks(GameLanguage.Japanese), Is.EqualTo(new[] { "audio_base", @"languages\en\voice\audio_wem_en", @"languages\ja\text\local", @"languages\ja\voice\audio_wem_ja" }));
        }

        [Test]
        public void EveryLanguage_HasPacksOfItsOwn()
        {
            AddPacks("local_en", "local_fr", "local_ge", "local_it", "local_sp", "local_latam", "local_pl", "local_ru", "local_cz", "local_tr", "local_ja", "local_kr", "local_br", "local_cn", "local_zh");

            var languages = Enum.GetValues<GameLanguage>().Where(x => x != GameLanguage.SameAsGame);

            Assert.That(languages.SelectMany(GetLoadedPacks), Is.EquivalentTo(_packFilePaths.Select(GetPackName)));
        }

        [Test]
        public void EveryGame_ListsItsLanguagesOnceStartingWithEnglish()
        {
            foreach (var game in GameInformationDatabase.Games.Values)
            {
                Assert.That(game.Languages.First(), Is.EqualTo(GameLanguage.English), game.DisplayName);
                Assert.That(game.Languages, Is.Unique.And.Not.Contain(GameLanguage.SameAsGame), game.DisplayName);
            }
        }
    }
}
