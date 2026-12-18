using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs.PackFileTree.Utility
{
    internal static class ProjectSettingsFileNotice
    {
        /// <summary>The items that can be put at their paths in the pack. A file that would replace a project's settings is
        /// left out, and the user is told.</summary>
        public static List<T> LeaveOut<T>(IPackFileContainer container, IEnumerable<T> items, Func<T, string> getPath, IMessageDialogs dialogs, LocalizationManager localization)
        {
            var all = items.ToList();
            if (container.ContainerType != PackFileContainerType.SystemFolder)
                return all;

            var settingsFile = all.Select(getPath).FirstOrDefault(SystemFolderContainer.IsProjectSettingsFile);
            if (settingsFile == null)
                return all;

            dialogs.ShowDialogBox(string.Format(localization.Get("PackFileTree.ProjectSettingsFileLeftOut"), settingsFile, container.Name), localization.Get("Dialog.ErrorTitle"));
            return all.Where(x => SystemFolderContainer.IsProjectSettingsFile(getPath(x)) == false).ToList();
        }
    }
}
