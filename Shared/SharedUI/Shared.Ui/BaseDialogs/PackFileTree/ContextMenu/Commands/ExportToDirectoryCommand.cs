using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class ExportToDirectoryCommand(PackExportService packExportService, IStandardDialogs standardDialogs, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<ExportToDirectoryCommand>();

        public string GetDisplayName(TreeNode node) => "Export to system folder";
        public bool ShouldAdd(TreeNode node) => node.NodeType == NodeType.Directory || node.NodeType == NodeType.Root || (node.NodeType == NodeType.File && TreeNodeHelper.GetPackFile(node) != null);
        public bool IsEnabled(TreeNode node) => true;

        private TreeNode _node = null!;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        public void Execute()
        {
            var container = TreeNodeHelper.GetPackFileContainer(_node);
            if (container == null)
            {
                _logger.Here().Warning($"Export blocked because no container was resolved for '{CommandLoggingHelper.DescribeNode(_node)}'");
                standardDialogs.ShowDialogBox("Unable to resolve selected packfile");
                return;
            }

            var folderDialogResult = standardDialogs.ShowSystemFolderBrowserDialog();
            if (folderDialogResult.Result && !string.IsNullOrEmpty(folderDialogResult.FolderPath))
            {
                _logger.Here().Information($"Exporting node '{CommandLoggingHelper.DescribeNode(_node)}' to system folder '{folderDialogResult.FolderPath}'");
                var fileCounter = packExportService.Export(container, _node.NodeType == NodeType.Root ? "" : _node.GetFullPath(), folderDialogResult.FolderPath);
                standardDialogs.ShowDialogBox($"{fileCounter} files exported!", "Export");
                _logger.Here().Information($"Exported {fileCounter} file(s) from '{CommandLoggingHelper.DescribeNode(_node)}' to '{folderDialogResult.FolderPath}'");
            }
            else
            {
                _logger.Here().Information($"Export cancelled for node '{CommandLoggingHelper.DescribeNode(_node)}'");
            }
        }
    }
}
