using System.IO;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace AssetEditor.UiCommands
{
    /// <summary>Creates a project from an open pack, as File ▸ Create project from Packfile does, with the pack already chosen.</summary>
    public class CreateProjectFromPackCommand(IUiCommandFactory uiCommandFactory, LocalizationManager localizationManager) : IContextMenuCommand
    {
        private TreeNode _node = null!;

        public string GetDisplayName(TreeNode node) => localizationManager.Get("MenuBar.File.ImportPackAsProject");

        public bool ShouldAdd(TreeNode node)
        {
            var container = TreeNodeHelper.GetPackFileContainer(node);
            if (node.NodeType != NodeType.Root || container == null)
                return false;

            return container.IsCaPackFile == false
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
            var packPath = TreeNodeHelper.GetPackFileContainer(_node)?.SystemFilePath;
            if (packPath == null)
                return;

            uiCommandFactory.Create<ImportPackAsAsProjectCommand>().Open(packPath);
        }
    }
}
