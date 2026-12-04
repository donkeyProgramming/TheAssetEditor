using System.IO;
using Shared.Core.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Editors.Shared.Core.ImportExport.Exporting
{
    public class ExportFileContextMenuHelper : IExportFileContextMenuHelper
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IEnumerable<IExporterViewModel> _exporterViewModels;
        private readonly IStandardDialogs _standardDialogs;

        public ExportFileContextMenuHelper(IUiCommandFactory uiCommandFactory, IEnumerable<IExporterViewModel> exporterViewModels, IStandardDialogs standardDialogs)
        {
            _uiCommandFactory = uiCommandFactory;
            _exporterViewModels = exporterViewModels;
            _standardDialogs = standardDialogs;
        }

        public bool CanExportFile(PackFile packFile) => HasExporterFor(packFile);

        public void ShowDialog(PackFile packFile)
        {
            if (!HasExporterFor(packFile))
            {
                _standardDialogs.ShowDialogBox(NoExporterMessage(packFile), "Export");
                return;
            }

            _uiCommandFactory.Create<DisplayExportFileToolCommand>(x => x.Configure(packFile)).Execute();
        }

        bool HasExporterFor(PackFile packFile) => _exporterViewModels.Any(x => x.CanExportFile(packFile) != ExportSupportEnum.NotSupported);

        internal static string NoExporterMessage(PackFile packFile)
        {
            var extension = Path.GetExtension(packFile.Name);
            var kind = string.IsNullOrEmpty(extension) ? "this file" : $"{extension} files";
            return $"No exporter for {kind} is turned on. Exporters come from plugins, such as glTF Import and Export; turn them on in Settings > Plugins.";
        }
    }
}
