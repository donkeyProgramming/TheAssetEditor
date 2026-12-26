using System.IO;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace AssetEditor.UiCommands
{
    /// <summary>Reopens a pack being edited directly as read-only, the reverse of Set as Editable.</summary>
    public class SetPackAsReadOnlyCommand(IPackFileService packFileService, IUiCommandFactory uiCommandFactory, LocalizationManager localizationManager) : IContextMenuCommand
    {
        private TreeNode _node = null!;

        public string GetDisplayName(TreeNode node) => localizationManager.Get("PackFileTree.ContextMenu.SetAsReadOnly");

        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            if (node.NodeType != NodeType.Root || container == null)
                return false;

            return container.IsReadOnly == false
                && container.IsCaPackFile == false
                && container.ContainerType == PackFileContainerType.Normal
                && File.Exists(container.SystemFilePath);
        }

        public bool IsEnabled(TreeNode node) => true;

        public void Configure(TreeNode node)
        {
            _node = node;
        }

        public void Execute()
        {
            var container = TreeNodeHelper.GetPackFileContainer(_node);
            var packPath = container?.SystemFilePath;
            if (container == null || packPath == null)
                return;

            // Closing it asks about unsaved changes, as closing the pack does
            packFileService.UnloadPackContainer(container);

            // Still loaded when the user chose to keep it open
            if (packFileService.IsPackFileLoaded(packPath))
                return;

            uiCommandFactory.Create<ImportReferencePackCommand>(x => x.Configure(packPath)).Execute();
        }
    }
}
