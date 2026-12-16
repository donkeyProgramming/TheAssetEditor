using System.IO;
using Shared.Core.ErrorHandling;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.History;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class DeleteNodeCommand(IPackFileService packFileService, FileExplorerHistory history, IStandardDialogs standardDialogs, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<DeleteNodeCommand>();

        public string GetDisplayName(TreeNode node) => localization.Get("PackFileTree.ContextMenu.Delete");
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

        public void Execute()
        {
            var container = NodePack.FindEditable(_node, standardDialogs, localization, _logger);
            if (container == null)
                return;

            var isProject = container.ContainerType == PackFileContainerType.SystemFolder;
            // Only the tree knows these, so Undo has to be told to bring them back
            var emptyFolders = _node.EnumerateAllNodesDepthFirst().Where(x => x.NodeType == NodeType.Directory && !x.HasChildren).Select(x => x.GetFullPath()).ToArray();

            try
            {
                using var recording = history.Record(string.Format(localization.Get("PackFileTree.Undo.Delete"), _node.Name), emptyFolders);
                if (_node.NodeType == NodeType.File)
                {
                    var packFile = TreeNodeHelper.GetPackFile(_node);
                    if (packFile == null)
                        return;

                    _logger.Here().Information($"Deleting file node '{CommandLoggingHelper.DescribeNode(_node)}'");
                    packFileService.DeleteFile(container, packFile);
                }
                else if (_node.NodeType == NodeType.Directory)
                {
                    _logger.Here().Information($"Deleting directory node '{CommandLoggingHelper.DescribeNode(_node)}'");
                    packFileService.DeleteFolder(container, _node.GetFullPath());
                }
            }
            catch (IOException exception) when (isProject)
            {
                _logger.Here().Error(exception, $"Could not move \"{_node.GetFullPath()}\" to the Recycle Bin");
                var error = string.Format(localization.Get("PackFileTree.RecycleFailed"), _node.Name);
                standardDialogs.ShowDialogBox(error, localization.Get("Dialog.ErrorTitle"));
            }
        }
    }
}
