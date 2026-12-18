using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.History;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class RenameNodeCommand(IPackFileService packFileService, FileExplorerHistory history, IStandardDialogs standardDialogs, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<RenameNodeCommand>();

        public string GetDisplayName(TreeNode node) => localization.Get("PackFileTree.ContextMenu.Rename");
       
        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            var packFile = TreeNodeHelper.GetPackFile(node);
            return container is { IsReadOnly: false } && ((node.NodeType == NodeType.File && packFile != null) || node.NodeType == NodeType.Directory);
        }

        public bool IsEnabled(TreeNode node) => true;

        private TreeNode _node = null!;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        // The tree also has empty folders, which the pack doesn't know about
        private bool IsNameTaken(IPackFileContainer container, string newName)
        {
            if (string.Equals(newName, _node.Name, StringComparison.OrdinalIgnoreCase))
                return false;

            var folder = _node.Parent?.GetFullPath();
            var isTaken = _node.Parent?.Children.Any(x => x != _node && string.Equals(x.Name, newName, StringComparison.OrdinalIgnoreCase)) == true
                || packFileService.IsPathTaken(container, string.IsNullOrEmpty(folder) ? newName : $"{folder}\\{newName}");
            if (isTaken)
            {
                _logger.Here().Information($"Rename of '{CommandLoggingHelper.DescribeNode(_node)}' to '{newName}' refused: the name is taken");
                standardDialogs.ShowDialogBox(string.Format(localization.Get("PackFileTree.NameTaken"), newName), localization.Get("Dialog.ErrorTitle"));
            }
            return isTaken;
        }

        private IDisposable RecordRename(string newName) =>
            history.Record(string.Format(localization.Get("PackFileTree.Undo.Rename"), _node.Name, newName));

        public void Execute()
        {
            var container = NodePack.FindEditable(_node, standardDialogs, localization, _logger);
            if (container == null)
                return;

            if (_node.NodeType == NodeType.Directory)
            {
                var currentPath = _node.GetFullPath();
                var inputResult = standardDialogs.ShowTextInputDialog(localization.Get("PackFileTree.RenameFolder"), _node.Name);
                var newFolderName = inputResult.Result ? inputResult.Text.ToLower().Trim() : string.Empty;
                if (newFolderName.Any())
                {
                    if (IsNameTaken(container, newFolderName))
                        return;

                    // The tree names the node when it hears of the rename
                    _logger.Here().Information($"Renaming directory '{currentPath}' to '{newFolderName}'");
                    using (RecordRename(newFolderName))
                        packFileService.RenameDirectory(container, currentPath, newFolderName);
                }
                else
                {
                    _logger.Here().Information($"Rename directory cancelled for '{currentPath}'");
                }

            }
            else if (_node.NodeType == NodeType.File)
            {
                var currentPath = CommandLoggingHelper.DescribeNode(_node);
                var inputResult = standardDialogs.ShowTextInputDialog(localization.Get("PackFileTree.RenameFile"), _node.Name);
                var newFileName = inputResult.Result ? inputResult.Text.ToLower().Trim() : string.Empty;
                if (newFileName.Any())
                {
                    var packFile = TreeNodeHelper.GetPackFile(_node);
                    if (packFile == null || IsNameTaken(container, newFileName))
                        return;

                    _logger.Here().Information($"Renaming file '{currentPath}' to '{newFileName}'");
                    using (RecordRename(newFileName))
                        packFileService.RenameFile(container, packFile, newFileName);
                }
                else
                {
                    _logger.Here().Information($"Rename file cancelled for '{currentPath}'");
                }
            }
        }
    }
}
