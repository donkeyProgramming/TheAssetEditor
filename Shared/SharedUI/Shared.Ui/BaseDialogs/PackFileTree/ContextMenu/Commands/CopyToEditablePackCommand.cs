using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.History;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class CopyToEditablePackCommand(IPackFileService packFileService, FileExplorerHistory history, IStandardDialogs standardDialogs, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<CopyToEditablePackCommand>();

        public string GetDisplayName(TreeNode node) => localization.Get("PackFileTree.ContextMenu.CopyToActiveProject");
        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            var editablePack = packFileService.GetEditablePack();
            return editablePack != null && container != null && editablePack != container;
        }
        public bool IsEnabled(TreeNode node) => true;

        private TreeNode _node = null!;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        public void Execute()
        {
            var editablePack = packFileService.GetEditablePack();
            if (editablePack == null)
            {
                _logger.Here().Warning($"Copy to editable pack requested for '{CommandLoggingHelper.DescribeNode(_node)}' but no editable pack is selected");
                standardDialogs.ShowDialogBox(localization.Get("PackFileTree.NoActiveProject"), localization.Get("Dialog.ErrorTitle"));
                return;
            }

            var container = NodePack.Find(_node, standardDialogs, localization, _logger);
            if (container == null)
                return;

            var files = ProjectSettingsFileNotice.LeaveOut(editablePack, _node.GetAllChildFileNodes(), x => x.GetFullPath(), standardDialogs, localization);
            if (files.Count == 0)
                return;

            if (ReplaceFilesQuestion.MayReplace(editablePack, files.Select(x => x.GetFullPath()), standardDialogs, localization) == false)
                return;

            using (standardDialogs.ShowWaitCursor())
            using (history.Record(string.Format(localization.Get("PackFileTree.Undo.Copy"), _node.Name)))
            {
                _logger.Here().Information($"Copying {files.Count} file(s) from '{CommandLoggingHelper.DescribeNode(_node)}' to editable pack '{CommandLoggingHelper.DescribePack(editablePack)}'");
                foreach (var file in files)
                    packFileService.CopyFileFromOtherPackFile(container, file.GetFullPath(), editablePack);

                _logger.Here().Information($"Copied {files.Count} file(s) from '{CommandLoggingHelper.DescribeNode(_node)}' to editable pack '{CommandLoggingHelper.DescribePack(editablePack)}'");
            }
        }
    }
}
