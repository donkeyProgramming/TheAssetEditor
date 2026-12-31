using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Reflection;
using Shared.Core.Games;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Settings;

namespace Editors.Audio.Shared.GameInformation.Warhammer3
{
    // TODO: Need game-level abstraction for all these game settings (not just languages)
    public enum Wh3Language
    {
        [Display(Name = "chinese")] Chinese,
        [Display(Name = "english(uk)")] EnglishUK,
        [Display(Name = "french(france)")] FrenchFrance,
        [Display(Name = "german")] German,
        [Display(Name = "italian")] Italian,
        [Display(Name = "polish")] Polish,
        [Display(Name = "russian")] Russian,
        [Display(Name = "spanish(spain)")] SpanishSpain,

        // SoundBanks with sfx as the language are stored directly in the "wwise" folder as they're used by all languages
        [Display(Name = "sfx")] Sfx 
    }

    public static class Wh3LanguageInformation
    {
        private static readonly Dictionary<Wh3Language, string> s_nameByLanguage = Enum.GetValues<Wh3Language>().ToDictionary(language => language, GetDisplayName);

        // The language of the audio the game was loaded in, from the Game Language setting
        public static Wh3Language GetGameLanguage(ApplicationSettingsService applicationSettingsService)
        {
            var settings = applicationSettingsService.CurrentSettings;
            var gameDataFolder = applicationSettingsService.GetGamePathForGame(settings.ActiveGame);
            if (Directory.Exists(gameDataFolder) == false)
                return Wh3Language.EnglishUK;

            var packFilePaths = ManifestHelper.GetPackFilesFromManifest(gameDataFolder, out _);
            var gameLanguageHelper = new GameLanguageHelper(settings.GameLanguage, gameDataFolder, packFilePaths);
            return GetLanguage(gameLanguageHelper.AudioLanguage);
        }

        private static Wh3Language GetLanguage(GameLanguage gameLanguage)
        {
            return gameLanguage switch
            {
                GameLanguage.SimplifiedChinese => Wh3Language.Chinese,
                GameLanguage.TraditionalChinese => Wh3Language.Chinese,
                GameLanguage.French => Wh3Language.FrenchFrance,
                GameLanguage.German => Wh3Language.German,
                GameLanguage.Italian => Wh3Language.Italian,
                GameLanguage.Polish => Wh3Language.Polish,
                GameLanguage.Russian => Wh3Language.Russian,
                GameLanguage.Spanish => Wh3Language.SpanishSpain,
                _ => Wh3Language.EnglishUK,
            };
        }

        public static string GetLanguageAsString(Wh3Language language) => s_nameByLanguage[language];

        private static string GetDisplayName(Wh3Language language)
        {
            var field = typeof(Wh3Language).GetField(language.ToString());
            var display = field?.GetCustomAttribute<DisplayAttribute>();
            if (display != null)
                return display.GetName();
            return language.ToString();
        }

        public static List<string> GetAllLanguages()
        {
            var languages = new List<string>();
            foreach (Wh3Language language in Enum.GetValues(typeof(Wh3Language)))
                languages.Add(GetLanguageAsString(language));
            return languages;
        }

        public static Wh3Language GetLanguageFromBnkFilePath(string bnkFilePath)
        {
            var normalisedPath = bnkFilePath.Replace('/', '\\');
            foreach (var language in Enum.GetValues<Wh3Language>())
            {
                if (normalisedPath.Contains($"\\{GetLanguageAsString(language)}\\", StringComparison.OrdinalIgnoreCase))
                    return language;
            }

            return Wh3Language.Sfx;
        }
    }
}
