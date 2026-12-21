using System.IO;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace AssetEditor.UiCommands
{
    /// <summary>Reopens a mod pack opened read-only so it can be edited directly.</summary>
    public class MakePackEditableCommand(IPackFileService packFileService, IPackFileContainerLoader packFileContainerLoader, IUiCommandFactory uiCommandFactory, LocalizationManager localizationManager) : IContextMenuCommand
    {
        private TreeNode _node = null!;

        public string GetDisplayName(TreeNode node) => localizationManager.Get("PackFileTree.ContextMenu.MakeEditable");

        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            if (node.NodeType != NodeType.Root || container == null)
                return false;

            return container.IsReadOnly
                && container.IsCaPackFile == false
                && container.ContainerType == PackFileContainerType.Normal
                && File.Exists(container.SystemFilePath)
                && packFileContainerLoader.IsGamePack(container.SystemFilePath) == false;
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

            packFileService.UnloadPackContainer(container);

            // Still loaded when the user chose to keep its files open
            if (packFileService.IsPackFileLoaded(packPath))
                return;

            uiCommandFactory.Create<OpenPackForEditingCommand>(x => x.Configure(packPath)).Execute();
        }
    }
}
