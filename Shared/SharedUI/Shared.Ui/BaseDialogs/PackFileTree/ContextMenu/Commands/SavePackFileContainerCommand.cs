using System.IO;
using Shared.Core.ErrorHandling;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class SavePackFileContainerCommand(PackSaveService packSaveService, IStandardDialogs standardDialogs, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<SavePackFileContainerCommand>();
        public string GetDisplayName(TreeNode node) => localization.Get("PackFileTree.ContextMenu.Save");
        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            return node.NodeType == NodeType.Root && container is { IsReadOnly: false };
        }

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

            // Still labelled Save for a project until the File Explorer's menu is reworked, but a project is built
            if (container.ContainerType == PackFileContainerType.SystemFolder)
                packSaveService.BuildPack(container);
            else
                packSaveService.Save(container);
        }
    }
}
