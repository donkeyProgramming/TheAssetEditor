using Shared.Core.PackFiles.Models;
using TreeNode = Shared.Ui.BaseDialogs.PackFileTree.TreeNode;

namespace Editors.Shared.Core.ImportExport
{
    /// <summary>Asks for a file on disk and opens the Import window for it, with the importers the enabled plugins add.</summary>
    public interface IImportFileContextMenuHelper
    {
        void ShowDialog(IPackFileContainer container, TreeNode node);
    }
}
