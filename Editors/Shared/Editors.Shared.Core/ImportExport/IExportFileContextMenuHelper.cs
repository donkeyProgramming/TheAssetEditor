using Shared.Core.PackFiles.Models;

namespace Editors.Shared.Core.ImportExport
{
    /// <summary>Opens the Export window for a pack file, with the exporters the enabled plugins add.</summary>
    public interface IExportFileContextMenuHelper
    {
        /// <summary>Whether any registered exporter takes the file.</summary>
        bool CanExportFile(PackFile packFile);

        /// <summary>Opens the Export window, or says that no enabled plugin exports this kind of file.</summary>
        void ShowDialog(PackFile packFile);
    }
}
