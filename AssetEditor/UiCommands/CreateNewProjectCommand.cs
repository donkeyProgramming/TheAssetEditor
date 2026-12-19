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
        private readonly ISystemFolderContainerFactory _systemFolderContainerFactory;
        private readonly IStandardDialogs _standardDialogs;
        private readonly AssetEditorProjectFileService _projectFileService;
        private readonly IFileSystemAccess _fileSystemAccess;
        private readonly LocalizationManager _localizationManager;

        public CreateNewProjectCommand(
            IPackFileService packFileService,
            ISystemFolderContainerFactory systemFolderContainerFactory,
            IStandardDialogs standardDialogs,
            AssetEditorProjectFileService projectFileService,
            IFileSystemAccess fileSystemAccess,
            LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _systemFolderContainerFactory = systemFolderContainerFactory;
            _standardDialogs = standardDialogs;
            _projectFileService = projectFileService;
            _fileSystemAccess = fileSystemAccess;
            _localizationManager = localizationManager;
        }

        public void Execute()
        {
            var window = new NewProjectWindow(_projectFileService, _fileSystemAccess, _localizationManager);
            if (window.ShowDialog() == true)
                Create(window.Project);
        }

        public void Create(NewProjectDetails project)
        {
            try
            {
                _fileSystemAccess.DirectoryCreateDirectory(project.FolderPath);
                _projectFileService.Save(project.FilePath, new AssetEditorProjectFile
                {
                    OutputPath = project.OutputPath,
                    EnablePackFileCorruptionDetection = project.EnablePackFileCorruptionDetection
                });
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("NewProjectWindow.CreateFailed"), exception.Message), _localizationManager.Get("NewProjectWindow.ErrorTitle"));
                return;
            }

            var folderPack = _systemFolderContainerFactory.Create(project.FilePath);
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
