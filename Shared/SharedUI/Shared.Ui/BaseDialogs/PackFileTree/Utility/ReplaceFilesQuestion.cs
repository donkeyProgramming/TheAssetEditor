using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs.PackFileTree.Utility
{
    internal static class ReplaceFilesQuestion
    {
        const int MaxListed = 10;

        /// <summary>Asked before files are put at these paths: true when the pack has none of them, or the user agrees to
        /// replace the ones it has.</summary>
        public static bool MayReplace(IPackFileContainer container, IEnumerable<string> paths, IMessageDialogs dialogs, LocalizationManager localization)
        {
            var existing = paths.Where(container.ContainsFile).ToList();
            if (existing.Count == 0)
                return true;

            var listed = string.Join("\n", existing.Take(MaxListed));
            if (existing.Count > MaxListed)
                listed += "\n...";
            var message = string.Format(localization.Get("PackFileTree.ReplaceFiles"), container.Name, existing.Count, listed);
            return dialogs.ShowYesNoBox(message, localization.Get("PackFileTree.ReplaceFilesTitle")) == ShowMessageBoxResult.OK;
        }
    }
}
