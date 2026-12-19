using System.IO;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs;

namespace AssetEditor.UiCommands
{
    public class CreateNewProjectCommand : IAeCommand
    {
        private readonly IPackFileService _packFileService;
        private readonly IStandardDialogs _standardDialogs;
        private readonly ISystemFolderContainerFactory _systemFolderContainerFactory;
        private readonly AssetEditorProjectFileService _projectFileService;
        private readonly LocalizationManager _localizationManager;

        public CreateNewProjectCommand(
            IPackFileService packFileService,
            IStandardDialogs standardDialogs,
            ISystemFolderContainerFactory systemFolderContainerFactory,
            AssetEditorProjectFileService projectFileService,
            LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _standardDialogs = standardDialogs;
            _systemFolderContainerFactory = systemFolderContainerFactory;
            _projectFileService = projectFileService;
            _localizationManager = localizationManager;
        }

        public void Execute()
        {
            var window = new NewProjectWindow(_projectFileService, _localizationManager);
            if (window.ShowDialog() != true)
                return;

            if (string.IsNullOrWhiteSpace(window.SelectedFolderPath))
            {
                _standardDialogs.ShowDialogBox("No folder was selected", "Error");
                return;
            }

            if (string.IsNullOrWhiteSpace(window.SelectedOutputFolderPath))
            {
                _standardDialogs.ShowDialogBox("No output folder was selected", "Error");
                return;
            }

            var projectFilePath = AssetEditorProjectFileService.GetDefaultPath(window.SelectedFolderPath);
            _projectFileService.Save(projectFilePath, new AssetEditorProjectFile
            {
                OutputPath = Path.Combine(window.SelectedOutputFolderPath, Path.GetFileNameWithoutExtension(projectFilePath) + ".pack"),
                EnablePackFileCorruptionDetection = window.EnablePackFileCorruptionDetection
            });
            var folderPack = _systemFolderContainerFactory.Create(projectFilePath);
            // Refused, e.g. already open or no game packs loaded: don't make a project that isn't loaded the editable pack
            if (_packFileService.AddContainer(folderPack) == null)
            {
                (folderPack as IDisposable)?.Dispose();
                return;
            }
            _packFileService.SetEditablePack(folderPack);
        }
    }
}
