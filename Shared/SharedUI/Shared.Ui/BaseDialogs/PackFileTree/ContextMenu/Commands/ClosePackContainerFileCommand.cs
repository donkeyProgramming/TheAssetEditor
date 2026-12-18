using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    public class ClosePackContainerFileCommand(IPackFileService packFileService, IStandardDialogs standardDialogs, LocalizationManager localization, IScopedLogger scopedLogger) : IContextMenuCommand
    {
        private readonly ILogger _logger = scopedLogger.ForContext<ClosePackContainerFileCommand>();

        public string GetDisplayName(TreeNode node) => localization.Get("PackFileTree.ContextMenu.Close");
        public bool ShouldAdd(TreeNode node) => node.NodeType == NodeType.Root;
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

            var packDescription = CommandLoggingHelper.DescribePack(container);
            var question = packFileService.HasUnsavedChanges(container)
                ? string.Format(localization.Get("EditorManager.UnsavedChanges"), container.Name)
                : localization.Get("PackFileTree.ConfirmClose");
            if (standardDialogs.ShowYesNoBox(question, localization.Get("PackFileTree.ContextMenu.Close")) == ShowMessageBoxResult.OK)
            {
                _logger.Here().Information($"Closing pack file container '{packDescription}' from context menu");
                packFileService.UnloadPackContainer(container);
            }
            else
            {
                _logger.Here().Information($"Close cancelled for pack file container '{packDescription}'");
            }
        }
    }


}
