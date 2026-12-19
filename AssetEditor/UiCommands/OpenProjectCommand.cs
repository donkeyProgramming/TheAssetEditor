using System.IO;
using System.Text.Json;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace AssetEditor.UiCommands
{
    public class OpenProjectCommand : IAeCommand
    {
        private const string ProjectFilter = $"Asset Editor Project (*{AssetEditorProjectFile.Extension}, {AssetEditorProjectFile.OldFileName})|*{AssetEditorProjectFile.Extension};{AssetEditorProjectFile.OldFileName}";

        private readonly IPackFileService _packFileService;
        private readonly ISystemFolderContainerFactory _systemFolderContainerFactory;
        private readonly IStandardDialogs _standardDialogs;
        private readonly AssetEditorProjectFileService _projectFileService;
        private readonly IFileSystemAccess _fileSystemAccess;
        private readonly LocalizationManager _localizationManager;

        public OpenProjectCommand(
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
            var dialog = _standardDialogs.ShowSystemOpenFileDialog(filter: ProjectFilter);
            if (dialog.Result == false || dialog.FilePaths.Count == 0)
                return;

            // The dialog also takes the name of any other file, typed in
            var filePath = dialog.FilePaths[0];
            if (AssetEditorProjectFile.HasProjectFileName(Path.GetFileName(filePath)) == false)
            {
                ShowError("OpenProjectCommand.NotAProjectFile", filePath);
                return;
            }

            Open(filePath);
        }

        /// <param name="path">The project file, or the project's folder, which is what Open Recent used to remember.</param>
        public void Open(string path)
        {
            // An old project file is only used when there is no new one
            if (AssetEditorProjectFile.IsOld(path) || _fileSystemAccess.FileExists(path) == false)
            {
                if (FindProjectFile(path) is not string foundPath)
                    return;
                path = foundPath;
            }

            if (AssetEditorProjectFile.IsOld(path))
            {
                if (TryUpdate(path) is not string updatedPath)
                    return;
                path = updatedPath;
            }

            IPackFileContainer container;
            try
            {
                container = _systemFolderContainerFactory.Create(path);
            }
            catch (NewerProjectFileException exception)
            {
                ShowError("OpenProjectCommand.NewerProjectFile", exception.Path);
                return;
            }

            // Refused, e.g. already open or no game packs loaded: don't make a project that isn't loaded the editable pack
            if (_packFileService.AddContainer(container) == null)
            {
                (container as IDisposable)?.Dispose();
                return;
            }
            _packFileService.SetEditablePack(container);
        }

        // For a folder, an old project file, or one that isn't there any more, which may only have been renamed
        private string? FindProjectFile(string path)
        {
            var folderPath = AssetEditorProjectFile.HasProjectFileName(Path.GetFileName(path)) ? Path.GetDirectoryName(path)! : path;
            if (_fileSystemAccess.DirectoryExists(folderPath) == false)
            {
                ShowError("OpenProjectCommand.NotFound", path);
                return null;
            }

            var projectFiles = _projectFileService.Find(folderPath);
            if (projectFiles.Count == 1)
                return projectFiles[0];

            if (projectFiles.Count == 0)
                ShowError("OpenProjectCommand.NoProjectFile", folderPath);
            else
                ShowError("OpenProjectCommand.SeveralProjectFiles", string.Join("\n", projectFiles));
            return null;
        }

        private string? TryUpdate(string oldFilePath)
        {
            try
            {
                return _projectFileService.Update(oldFilePath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                ShowError("OpenProjectCommand.UpdateFailed", exception.Message);
                return null;
            }
        }

        private void ShowError(string messageKey, string detail) =>
            _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get(messageKey), detail), _localizationManager.Get("OpenProjectCommand.ErrorTitle"));
    }
}
