using Shared.Core.ErrorHandling;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.History;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class CopyToActiveCommand(IPackFileService packFileService, FileExplorerHistory history, IStandardDialogs standardDialogs, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<CopyToActiveCommand>();

        public string GetDisplayName(TreeNode node)
        {
            if (packFileService.GetActiveContainer()?.ContainerType == PackFileContainerType.SystemFolder)
                return localization.Get("PackFileTree.ContextMenu.CopyToActiveProject");
            return localization.Get("PackFileTree.ContextMenu.CopyToActivePack");
        }

        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            var activeContainer = packFileService.GetActiveContainer();
            return activeContainer != null && container != null && activeContainer != container;
        }
        public bool IsEnabled(TreeNode node) => true;

        private TreeNode _node = null!;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        public void Execute()
        {
            var activeContainer = packFileService.GetActiveContainer();
            if (activeContainer == null)
            {
                _logger.Here().Warning($"Copy to active pack or project requested for '{CommandLoggingHelper.DescribeNode(_node)}' but no active pack or project is selected");
                standardDialogs.ShowDialogBox(localization.Get("Dialog.NoActivePackOrProject"), localization.Get("Dialog.ErrorTitle"));
                return;
            }

            var container = NodePack.Find(_node, standardDialogs, localization, _logger);
            if (container == null)
                return;

            var files = ProjectFileNotice.LeaveOut(activeContainer, _node.GetAllChildFileNodes(), x => x.GetFullPath(), standardDialogs, localization);
            if (files.Count == 0)
                return;

            if (ReplaceFilesQuestion.MayReplace(activeContainer, files.Select(x => x.GetFullPath()), standardDialogs, localization) == false)
                return;

            using (standardDialogs.ShowWaitCursor())
            using (history.Record(string.Format(localization.Get("PackFileTree.Undo.Copy"), _node.Name)))
            {
                _logger.Here().Information($"Copying {files.Count} file(s) from '{CommandLoggingHelper.DescribeNode(_node)}' to active pack or project '{CommandLoggingHelper.DescribePack(activeContainer)}'");
                foreach (var file in files)
                    packFileService.CopyFileFromOtherPackFile(container, file.GetFullPath(), activeContainer);

                _logger.Here().Information($"Copied {files.Count} file(s) from '{CommandLoggingHelper.DescribeNode(_node)}' to active pack or project '{CommandLoggingHelper.DescribePack(activeContainer)}'");
            }
        }
    }
}
