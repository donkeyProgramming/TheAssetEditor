using Shared.Core.Games;

namespace Shared.Core.PackFiles.Models.Containers
{
    // A game file that not every language uses, and the language that does. The text and the audio languages are chosen
    // separately, so a file is for one or the other. Null means that the language makes no difference.
    internal sealed record LanguageFile(string Path, PackFile File, GameLanguage? TextLanguage, GameLanguage? AudioLanguage)
    {
        public bool IsUsedIn(GameLanguageHelper gameLanguageHelper)
        {
            return (TextLanguage == null || TextLanguage == gameLanguageHelper.TextLanguage)
                && (AudioLanguage == null || AudioLanguage == gameLanguageHelper.AudioLanguage);
        }
    }
}
