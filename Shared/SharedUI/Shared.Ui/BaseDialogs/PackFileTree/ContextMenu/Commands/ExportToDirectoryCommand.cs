using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class ExportToDirectoryCommand(PackExportService packExportService, IStandardDialogs standardDialogs, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<ExportToDirectoryCommand>();

        public string GetDisplayName(TreeNode node) => localization.Get("PackFileTree.ContextMenu.ExportToFolder");
        public bool ShouldAdd(TreeNode node) => node.NodeType == NodeType.Directory || node.NodeType == NodeType.Root || (node.NodeType == NodeType.File && TreeNodeHelper.GetPackFile(node) != null);
        public bool IsEnabled(TreeNode node) => true;

        private TreeNode _node = null!;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        public void Execute()
        {
            var container = NodePack.Find(_node, standardDialogs, localization, _logger);
            if (container == null)
                return;

            var nodePath = _node.NodeType == NodeType.Root ? "" : _node.GetFullPath();

            // A single file has nothing to filter
            PackExportFilter? filter = null;
            if (_node.NodeType != NodeType.File)
            {
                filter = standardDialogs.ShowPackExportFilterDialog(packExportService.Analyse(container, nodePath));
                if (filter == null)
                {
                    _logger.Here().Information($"Export cancelled for node '{CommandLoggingHelper.DescribeNode(_node)}'");
                    return;
                }
            }

            var folderDialogResult = standardDialogs.ShowSystemFolderBrowserDialog();
            if (folderDialogResult.Result && !string.IsNullOrEmpty(folderDialogResult.FolderPath))
            {
                _logger.Here().Information($"Exporting node '{CommandLoggingHelper.DescribeNode(_node)}' to system folder '{folderDialogResult.FolderPath}'");
                var result = packExportService.Export(container, nodePath, folderDialogResult.FolderPath, filter);
                var message = string.Format(localization.Get("PackFileTree.Exported"), result.ExportedCount);
                if (result.LeftOut.Count > 0)
                    message += "\n\n" + string.Format(localization.Get("PackFileTree.ExportLeftOut"), PackExportService.ListPaths(result.LeftOut));
                standardDialogs.ShowDialogBox(message, localization.Get("PackFileTree.ContextMenu.ExportToFolder"));
                _logger.Here().Information($"Exported {result.ExportedCount} file(s) from '{CommandLoggingHelper.DescribeNode(_node)}' to '{folderDialogResult.FolderPath}', leaving out {result.LeftOut.Count}");
            }
            else
            {
                _logger.Here().Information($"Export cancelled for node '{CommandLoggingHelper.DescribeNode(_node)}'");
            }
        }
    }
}
