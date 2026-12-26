using Shared.Core.ErrorHandling;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class SetAsActiveCommand(IPackFileService packFileService, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<SetAsActiveCommand>();

        public string GetDisplayName(TreeNode node)
        {
            if (TreeNodeHelper.GetPackFileContainer(node)?.ContainerType == PackFileContainerType.SystemFolder)
                return localization.Get("PackFileTree.ContextMenu.SetAsActiveProject");
            return localization.Get("PackFileTree.ContextMenu.SetAsActivePack");
        }

        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            return node.NodeType == NodeType.Root && container is { IsReadOnly: false } && packFileService.GetActiveContainer() != container;
        }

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
                _logger.Here().Warning($"Set active pack or project blocked because no container was resolved for '{CommandLoggingHelper.DescribeNode(_node)}'");
                return;
            }

            _logger.Here().Information($"Setting pack file container '{CommandLoggingHelper.DescribePack(container)}' as active");
            packFileService.SetActiveContainer(container);
        }
    }
}
