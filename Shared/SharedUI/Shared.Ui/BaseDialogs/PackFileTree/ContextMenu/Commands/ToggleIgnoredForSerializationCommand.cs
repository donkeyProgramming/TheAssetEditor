using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class ToggleIgnoredForSerializationCommand(LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<ToggleIgnoredForSerializationCommand>();
        private TreeNode _node = null!;

        public string GetDisplayName(TreeNode node)
        {
            var isIgnored = IsIgnored(node);
            return localization.Get(isIgnored ? "PackFileTree.ContextMenu.RemoveFromIgnored" : "PackFileTree.ContextMenu.AddToIgnored");
        }

        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            return node.NodeType == NodeType.File && container?.ContainerType == Shared.Core.Games.PackFileContainerType.SystemFolder;
        }

        public bool IsEnabled(TreeNode node) => true;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        public void Execute()
        {
            var container = TreeNodeHelper.GetPackFileContainer(_node);
            if (container?.PackFileSettings is not AssetEditorProjectFile projectFile)
            {
                _logger.Here().Warning("Ignore toggle blocked because no project was resolved for '{Node}'", CommandLoggingHelper.DescribeNode(_node));
                return;
            }

            var normalizedPath = PathNormalization.NormalizeFileName(_node.GetFullPath());
            if (projectFile.PackIgnoredPaths.Remove(normalizedPath))
            {
                _logger.Here().Information("Removed '{Path}' from PackIgnoredPaths in '{Pack}'", normalizedPath, CommandLoggingHelper.DescribePack(container));
            }
            else
            {
                projectFile.PackIgnoredPaths.Add(normalizedPath);
                _logger.Here().Information("Added '{Path}' to PackIgnoredPaths in '{Pack}'", normalizedPath, CommandLoggingHelper.DescribePack(container));
            }

            container.SaveSettings();

            // Refresh node visual state so icon converter re-evaluates.
            _node.NotifyNodeVisualChanged();
        }

        private static bool IsIgnored(TreeNode node)
        {
            return TreeNodeHelper.GetPackFileContainer(node)?.PackFileSettings is AssetEditorProjectFile projectFile
                && projectFile.IsIgnoredByPack(node.GetFullPath());
        }
    }
}
