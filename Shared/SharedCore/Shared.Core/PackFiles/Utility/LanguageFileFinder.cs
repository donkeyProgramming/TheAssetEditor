using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;

namespace Shared.Core.PackFiles.Utility
{
    // Each language's text packs have the same paths in them, and so does some games' audio. This finds the files that differ
    // between languages and which copy each language uses, so that one cache works for all of them.
    static class LanguageFileFinder
    {
        // The packs are in load order, so the last copy of a file is the one used
        public static List<LanguageFile> Find(List<PackFileContainer> packsInLoadOrder)
        {
            var textLanguages = GetUsableLanguages(packsInLoadOrder.Select(pack => GameLanguageHelper.GetTextLanguage(pack.SystemFilePath!)));
            var audioLanguages = GetUsableLanguages(packsInLoadOrder.Select(pack => GameLanguageHelper.GetAudioLanguage(pack.SystemFilePath!)));
            var languageFiles = new List<LanguageFile>();
            foreach (var (path, copies) in FindCopies(packsInLoadOrder))
            {
                if (copies.Exists(copy => copy.TextLanguage != null))
                    AddTextFiles(languageFiles, path, copies, textLanguages);
                else if (copies.Count > 1)
                    AddAudioFiles(languageFiles, path, copies, audioLanguages);
            }

            return languageFiles;
        }

        // GameLanguageHelper only chooses a language that has packs, or English
        private static List<GameLanguage> GetUsableLanguages(IEnumerable<GameLanguage?> packLanguages)
        {
            return packLanguages.OfType<GameLanguage>().Append(GameLanguage.English).Distinct().ToList();
        }

        private static Dictionary<string, List<Copy>> FindCopies(List<PackFileContainer> packsInLoadOrder)
        {
            var copiesByPath = new Dictionary<string, List<Copy>>();
            foreach (var pack in packsInLoadOrder.Where(IsForALanguage))
            {
                foreach (var path in pack.GetAllFiles().Keys)
                    copiesByPath.TryAdd(path, []);
            }

            if (copiesByPath.Count == 0)
                return copiesByPath;

            foreach (var pack in packsInLoadOrder)
            {
                var textLanguage = GameLanguageHelper.GetTextLanguage(pack.SystemFilePath!);
                var audioLanguage = GameLanguageHelper.GetAudioLanguage(pack.SystemFilePath!);
                foreach (var (path, file) in pack.GetAllFiles())
                {
                    if (copiesByPath.TryGetValue(path, out var copies))
                        copies.Add(new Copy(file, textLanguage, audioLanguage));
                }
            }

            return copiesByPath;
        }

        private static bool IsForALanguage(PackFileContainer pack)
        {
            return GameLanguageHelper.GetTextLanguage(pack.SystemFilePath!) != null || GameLanguageHelper.GetAudioLanguage(pack.SystemFilePath!) != null;
        }

        // Another language's text is never used, so a language without a copy doesn't have the file
        private static void AddTextFiles(List<LanguageFile> languageFiles, string path, List<Copy> copies, List<GameLanguage> textLanguages)
        {
            foreach (var language in textLanguages)
            {
                var copy = copies.FindLast(copy => copy.TextLanguage == null || copy.TextLanguage == language);
                if (copy != null)
                    languageFiles.Add(new LanguageFile(path, copy.File, language, null));
            }
        }

        // The audio of every language is loaded, so a language without a copy uses another's
        private static void AddAudioFiles(List<LanguageFile> languageFiles, string path, List<Copy> copies, List<GameLanguage> audioLanguages)
        {
            foreach (var language in audioLanguages)
            {
                var copy = copies.FindLast(copy => copy.AudioLanguage == null || copy.AudioLanguage == language) ?? copies[^1];
                languageFiles.Add(new LanguageFile(path, copy.File, null, language));
            }
        }

        private sealed record Copy(PackFile File, GameLanguage? TextLanguage, GameLanguage? AudioLanguage);
    }
}
