using System.IO;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs;

namespace AssetEditor.UiCommands
{
    public class ImportPackAsAsProjectCommand : IAeCommand
    {
        private readonly IPackFileService _packFileService;
        private readonly IPackFileContainerLoader _packFileContainerLoader;
        private readonly ISystemFolderContainerFactory _systemFolderContainerFactory;
        private readonly IStandardDialogs _standardDialogs;
        private readonly AssetEditorProjectFileService _projectFileService;
        private readonly IFileSystemAccess _fileSystemAccess;
        private readonly PackExportService _packExportService;
        private readonly LocalizationManager _localizationManager;

        public ImportPackAsAsProjectCommand(
            IPackFileService packFileService,
            IPackFileContainerLoader packFileContainerLoader,
            ISystemFolderContainerFactory systemFolderContainerFactory,
            IStandardDialogs standardDialogs,
            AssetEditorProjectFileService projectFileService,
            IFileSystemAccess fileSystemAccess,
            PackExportService packExportService,
            LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _packFileContainerLoader = packFileContainerLoader;
            _systemFolderContainerFactory = systemFolderContainerFactory;
            _standardDialogs = standardDialogs;
            _projectFileService = projectFileService;
            _fileSystemAccess = fileSystemAccess;
            _packExportService = packExportService;
            _localizationManager = localizationManager;
        }

        public void Execute()
        {
            var window = new NewProjectWindow(_projectFileService, _fileSystemAccess, _localizationManager, isFromPackfile: true);
            if (window.ShowDialog() == true)
                Create(window.Project);
        }

        public void Open(string packPath)
        {
            var window = new NewProjectWindow(_projectFileService, _fileSystemAccess, _localizationManager, isFromPackfile: true);
            window.SetPackfile(packPath);
            if (window.ShowDialog() == true)
                Create(window.Project);
        }

        public void Create(NewProjectDetails project)
        {
            var destinationFolder = project.FolderPath;
            var packContainer = _packFileContainerLoader.CreateFromPackFile(PackFileContainerType.Normal, project.PackfilePath, false);
            var allFiles = packContainer.GetAllFiles().ToDictionary(x => x.Key, x => x.Value);

            var problem = FindDestinationProblem(destinationFolder, Path.GetFileName(project.FilePath), allFiles.Keys.ToList());
            if (problem != null)
            {
                _standardDialogs.ShowDialogBox(problem, "Create project from Packfile");
                return;
            }

            var leftOut = PackExportService.FindPathsFolderCantHold(destinationFolder, allFiles.Keys);
            foreach (var leftOutPath in leftOut)
                allFiles.Remove(leftOutPath);

            var projectFile = new AssetEditorProjectFile
            {
                OutputPath = project.OutputPath,
                EnablePackFileCorruptionDetection = project.EnablePackFileCorruptionDetection
            };
            projectFile.CopyTypeAndDependencies(packContainer);

            try
            {
                using (_standardDialogs.ShowWaitCursor())
                    _packExportService.Unpack(allFiles, destinationFolder);

                // A pack with no files left its folder unmade
                _fileSystemAccess.DirectoryCreateDirectory(destinationFolder);
                _projectFileService.Save(project.FilePath, projectFile);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("NewProjectWindow.CreateFailed"), exception.Message), _localizationManager.Get("NewProjectWindow.ErrorTitle"));
                return;
            }

            var systemContainer = _systemFolderContainerFactory.Create(project.FilePath);
            // Refused, e.g. already open: don't make a project that isn't loaded the editable pack
            if (_packFileService.AddContainer(systemContainer) == null)
            {
                (systemContainer as IDisposable)?.Dispose();
                return;
            }
            _packFileService.SetEditablePack(systemContainer);

            if (leftOut.Count > 0)
                _standardDialogs.ShowDialogBox("These files were left out of the project, because a folder on disk can't hold them as they are in the pack:\n\n" + PackExportService.ListPaths(leftOut), "Create project from Packfile");
        }

        /// <summary>Why the pack's files can't be written into <paramref name="destinationFolder"/>, or null. Checked before
        /// writing anything: a folder that already had files in it got them overwritten wherever the pack had the same path,
        /// and a file in the pack with the project file's name would be overwritten by it.</summary>
        public static string? FindDestinationProblem(string destinationFolder, string projectFileName, IReadOnlyCollection<string> relativePaths)
        {
            if (Directory.Exists(destinationFolder) && Directory.EnumerateFileSystemEntries(destinationFolder).Any())
                return $"'{destinationFolder}' already has files or folders in it.\n\nCreate project from Packfile writes every file in the pack into the project folder, so pick an empty folder or make a new one.";

            if (relativePaths.Any(x => string.Equals(x.Replace('/', '\\').Trim('\\'), projectFileName, StringComparison.OrdinalIgnoreCase)))
                return $"The pack has a file named '{projectFileName}', which the project file would overwrite.\n\nGive the project another name.";

            return null;
        }
    }
}
