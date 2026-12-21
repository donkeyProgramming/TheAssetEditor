using System.IO;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace AssetEditor.UiCommands
{
    public class ImportReferencePackCommand : IAeCommand
    {
        private readonly IPackFileService _packFileService;
        private readonly IPackFileContainerLoader _packFileContainerLoader;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;
        private string _packPath = string.Empty;

        public ImportReferencePackCommand(
            IPackFileService packFileService,
            IPackFileContainerLoader packFileContainerLoader,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _packFileContainerLoader = packFileContainerLoader;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
        }

        public void Configure(string packPath)
        {
            _packPath = packPath;
        }

        public void Execute()
        {
            // The loader skips a missing file, which would give an empty pack
            if (File.Exists(_packPath) == false)
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("OpenPackForEditingCommand.NotFound"), _packPath), _localizationManager.Get("OpenPackForEditingCommand.Title"));
                return;
            }

            var container = _packFileContainerLoader.CreateFromPackFile(PackFileContainerType.Normal, _packPath, true);
            _packFileService.AddContainer(container, false);
        }
    }
}
