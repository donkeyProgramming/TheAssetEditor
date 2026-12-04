using System.IO;
using Shared.Core.Events;
using Shared.Core.Misc;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;

namespace Editors.Shared.Core.ImportExport.Importing
{
    public class DisplayImportFileToolCommand : IAeCommand
    {
        private readonly IEnumerable<IImporterViewModel> _importerViewModels;
        private readonly IAbstractFormFactory<ImportWindow> _importWindowFactory;
        private readonly IStandardDialogs _standardDialogs;
        private IPackFileContainer _packFileContainer = null!;
        private string _packPath = string.Empty;

        public DisplayImportFileToolCommand(IAbstractFormFactory<ImportWindow> importWindowFactory, IEnumerable<IImporterViewModel> importerViewModels, IStandardDialogs standardDialogs)
        {
            _importWindowFactory = importWindowFactory;
            _importerViewModels = importerViewModels;
            _standardDialogs = standardDialogs;
        }

        public void Configure(IPackFileContainer packFileContainer, string packPath)
        {
            _packFileContainer = packFileContainer;
            _packPath = packPath;
        }

        public void Execute()
        {
            if (!_importerViewModels.Any())
            {
                _standardDialogs.ShowDialogBox(NoImportersMessage, "Import");
                return;
            }

            var openFileDialog = new Microsoft.Win32.OpenFileDialog { Filter = GetFileDialogFilters() };
            if (openFileDialog.ShowDialog() != true)
                return;

            var diskFilePath = openFileDialog.FileName;
            var inputFile = new PackFile(diskFilePath, new FileSystemSource(diskFilePath));
            if (_importerViewModels.All(x => x.CanImportFile(inputFile) == ImportSupportEnum.NotSupported))
            {
                _standardDialogs.ShowDialogBox(NoImporterForFileMessage(diskFilePath), "Import");
                return;
            }

            var window = _importWindowFactory.Create();
            window.Initialize(_packFileContainer, _packPath, diskFilePath);
            window.ShowDialog();
        }

        internal const string NoImportersMessage = "No importer is turned on. Importers come from plugins, such as glTF Import and Export; turn them on in Settings > Plugins.";

        internal static string NoImporterForFileMessage(string diskFilePath)
        {
            var extension = Path.GetExtension(diskFilePath);
            var kind = string.IsNullOrEmpty(extension) ? "this file" : $"{extension} files";
            return $"No importer for {kind} is turned on. Importers come from plugins, such as glTF Import and Export; turn them on in Settings > Plugins.";
        }

        /// <summary>
        /// Makes a filter string for the file dialog ("Word Documents|*.doc|Excel Worksheets|*.xls" )
        /// Searching all importer view models for their supported file extensions
        /// </summary>        
        private string GetFileDialogFilters()
        {
            var fileExtentionFilters = "";
            foreach (var importViewModel in _importerViewModels) // generate file dialog filters, of all support file formats
            {
                var tempFilter = $"*{String.Join(";*", importViewModel.InputExtensions)}";
                fileExtentionFilters += $"{importViewModel.DisplayName} ({tempFilter}) |{tempFilter}|";
            }

            fileExtentionFilters += "All files (*.*)|*.*";

            return fileExtentionFilters;
        }
    }
}
