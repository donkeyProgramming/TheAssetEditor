namespace Shared.Core.Games
{
    // Decides which of a game's packs are loaded, by the language they are for. The text and the audio are worked out
    // separately, as a game can have text in a language without audio in it, or the other way round.
    class GameLanguageHelper
    {
        // The codes in language.txt and in the names and folders of packs, which aren't always the same for a language
        private static readonly Dictionary<string, GameLanguage> s_languagesByCode = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = GameLanguage.English,
            ["fr"] = GameLanguage.French,
            ["de"] = GameLanguage.German,
            ["ge"] = GameLanguage.German,
            ["it"] = GameLanguage.Italian,
            ["es"] = GameLanguage.Spanish,
            ["sp"] = GameLanguage.Spanish,
            ["latam"] = GameLanguage.LatinAmericanSpanish,
            ["pl"] = GameLanguage.Polish,
            ["po"] = GameLanguage.Polish,
            ["ru"] = GameLanguage.Russian,
            ["cz"] = GameLanguage.Czech,
            ["tr"] = GameLanguage.Turkish,
            ["ja"] = GameLanguage.Japanese,
            ["kr"] = GameLanguage.Korean,
            ["br"] = GameLanguage.BrazilianPortuguese,
            ["cn"] = GameLanguage.SimplifiedChinese,
            ["zh"] = GameLanguage.TraditionalChinese,
        };

        public GameLanguage TextLanguage { get; }
        public GameLanguage AudioLanguage { get; }

        public GameLanguageHelper(GameLanguage gameLanguage, string gameDataFolder, List<string> packFilePaths)
        {
            var gamesOwnLanguage = ReadGamesOwnLanguage(gameDataFolder);
            var preferredLanguage = gameLanguage;
            if (gameLanguage == GameLanguage.SameAsGame)
                preferredLanguage = gamesOwnLanguage;

            // A manifest can list packs that aren't installed
            var installedPackFilePaths = packFilePaths.Where(File.Exists).ToList();
            GameLanguage[] languagesByPreference = [preferredLanguage, gamesOwnLanguage];
            TextLanguage = FindInstalledLanguage(installedPackFilePaths.Select(GetTextLanguage), languagesByPreference);
            AudioLanguage = FindInstalledLanguage(installedPackFilePaths.Select(GetAudioLanguage), languagesByPreference);
        }

        // Each language's text packs have the same paths in them, so only one language can be loaded. The audio of every
        // language is loaded, as each has a folder of its own and the audio tools choose which one to use.
        public bool ShouldLoad(string packFilePath)
        {
            var textLanguage = GetTextLanguage(packFilePath);
            return textLanguage == null || textLanguage == TextLanguage;
        }

        public bool IsForAnotherLanguage(string packFilePath)
        {
            var textLanguage = GetTextLanguage(packFilePath);
            if (textLanguage != null)
                return textLanguage != TextLanguage;

            var audioLanguage = GetAudioLanguage(packFilePath);
            return audioLanguage != null && audioLanguage != AudioLanguage;
        }

        private static GameLanguage ReadGamesOwnLanguage(string gameDataFolder)
        {
            var languageFilePath = Path.Combine(gameDataFolder, "language.txt");
            if (File.Exists(languageFilePath) && s_languagesByCode.TryGetValue(File.ReadAllText(languageFilePath).Trim(), out var language))
                return language;

            return GameLanguage.English;
        }

        private static GameLanguage FindInstalledLanguage(IEnumerable<GameLanguage?> packLanguages, GameLanguage[] languagesByPreference)
        {
            var installedLanguages = packLanguages.ToHashSet();
            foreach (var language in languagesByPreference)
            {
                if (installedLanguages.Contains(language))
                    return language;
            }

            return GameLanguage.English;
        }

        private static GameLanguage? GetTextLanguage(string packFilePath) => GetPackLanguage(packFilePath, "local_", "text");

        private static GameLanguage? GetAudioLanguage(string packFilePath) => GetPackLanguage(packFilePath, "audio_", "voice");

        // Null for a pack that isn't for a language
        private static GameLanguage? GetPackLanguage(string packFilePath, string packPrefix, string packFolderName)
        {
            if (s_languagesByCode.TryGetValue(GetLanguageCode(packFilePath, packPrefix, packFolderName), out var language))
                return language;

            return null;
        }

        private static string GetLanguageCode(string packFilePath, string packPrefix, string packFolderName)
        {
            // Fruit of the Dragon has a folder for each language, such as languages\en\text\local.pack
            var folderPath = Path.GetDirectoryName(packFilePath);
            var languageFolderPath = Path.GetDirectoryName(folderPath);
            if (IsFolderNamed(folderPath, packFolderName) && IsFolderNamed(Path.GetDirectoryName(languageFolderPath), "languages"))
                return Path.GetFileName(languageFolderPath)!;

            // The other games have it in the pack's name, which can have more after it, such as local_en_shared_rome2
            var packName = Path.GetFileNameWithoutExtension(packFilePath);
            if (packName.StartsWith(packPrefix, StringComparison.OrdinalIgnoreCase))
                return packName[packPrefix.Length..].Split('_')[0];

            return string.Empty;
        }

        private static bool IsFolderNamed(string? folderPath, string name) => string.Equals(Path.GetFileName(folderPath), name, StringComparison.OrdinalIgnoreCase);
    }
}
