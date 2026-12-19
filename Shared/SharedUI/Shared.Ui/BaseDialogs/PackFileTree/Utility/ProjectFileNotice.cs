using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs.PackFileTree.Utility
{
    internal static class ProjectFileNotice
    {
        /// <summary>The items that can be put at their paths in the pack. A file that would replace the project file the
        /// project was opened with is left out, and the user is told.</summary>
        public static List<T> LeaveOut<T>(IPackFileContainer container, IEnumerable<T> items, Func<T, string> getPath, IMessageDialogs dialogs, LocalizationManager localization)
        {
            var all = items.ToList();
            if (container is not SystemFolderContainer project)
                return all;

            var projectFile = all.Select(getPath).FirstOrDefault(project.IsOwnProjectFile);
            if (projectFile == null)
                return all;

            dialogs.ShowDialogBox(string.Format(localization.Get("PackFileTree.ProjectFileLeftOut"), projectFile, container.Name), localization.Get("Dialog.ErrorTitle"));
            return all.Where(x => project.IsOwnProjectFile(getPath(x)) == false).ToList();
        }
    }
}
