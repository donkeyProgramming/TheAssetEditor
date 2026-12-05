using Shared.Core.Events;
using Shared.Core.PackFiles.Models;
using TreeNode = Shared.Ui.BaseDialogs.PackFileTree.TreeNode;

namespace Editors.Shared.Core.ImportExport.Importing
{
    public class ImportFileContextMenuHelper : IImportFileContextMenuHelper
    {
        private readonly IUiCommandFactory _uiCommandFactory;

        public ImportFileContextMenuHelper(IUiCommandFactory uiCommandFactory)
        {
            _uiCommandFactory = uiCommandFactory;
        }

        public void ShowDialog(IPackFileContainer container, TreeNode clickedNode) =>
            _uiCommandFactory.Create<DisplayImportFileToolCommand>(x => x.Configure(container, clickedNode.GetFullPath())).Execute();
    }
}
