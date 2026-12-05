using Shared.Core.PackFiles.Models;

namespace Editors.Shared.Core.ImportExport
{
    /// <summary>
    /// One choice in the Export window: a way to turn a pack file into a file on disk. A plugin adds one by
    /// registering it as IExporterViewModel. The window lists those whose <see cref="CanExportFile"/> isn't
    /// NotSupported, and shows the one that also implements IViewProvider with its view as its settings.
    /// </summary>
    public interface IExporterViewModel
    {
        public string DisplayName { get; }
        string OutputExtension { get; }
        string OutputFilter => $"File ({OutputExtension})|*{OutputExtension}";

        /// <summary>
        /// Gives an exporter view model the source file before its view is
        /// displayed or Execute is called. Existing exporters do not need
        /// source-specific setup, so the default implementation is a no-op.
        /// </summary>
        void Initialize(PackFile exportSource) { }

        public void Execute(PackFile exportSource, string outputPath, bool generateImporter);
        public ExportSupportEnum CanExportFile(PackFile file);
    }
}
