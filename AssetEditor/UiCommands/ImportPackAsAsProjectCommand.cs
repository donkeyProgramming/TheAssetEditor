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
        private readonly LocalizationManager _localizationManager;

        public ImportPackAsAsProjectCommand(
            IPackFileService packFileService,
            IPackFileContainerLoader packFileContainerLoader,
            ISystemFolderContainerFactory systemFolderContainerFactory,
            IStandardDialogs standardDialogs,
            AssetEditorProjectFileService projectFileService,
            IFileSystemAccess fileSystemAccess,
            LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _packFileContainerLoader = packFileContainerLoader;
            _systemFolderContainerFactory = systemFolderContainerFactory;
            _standardDialogs = standardDialogs;
            _projectFileService = projectFileService;
            _fileSystemAccess = fileSystemAccess;
            _localizationManager = localizationManager;
        }

        public void Execute()
        {
            var window = new NewProjectWindow(_projectFileService, _fileSystemAccess, _localizationManager, isFromPackfile: true);
            if (window.ShowDialog() == true)
                Create(window.Project);
        }

        public void Create(NewProjectDetails project)
        {
            var destinationFolder = project.FolderPath;
            var packContainer = _packFileContainerLoader.CreateFromPackFile(PackFileContainerType.Normal, project.PackfilePath, false);
            var allFiles = GetFilesToImport(packContainer);

            var problem = FindDestinationProblem(destinationFolder, allFiles.Keys.ToList());
            if (problem != null)
            {
                _standardDialogs.ShowDialogBox(problem, "Create project from Packfile");
                return;
            }

            var projectFile = new AssetEditorProjectFile
            {
                OutputPath = project.OutputPath,
                EnablePackFileCorruptionDetection = project.EnablePackFileCorruptionDetection
            };
            projectFile.CopyTypeAndDependencies(packContainer);

            try
            {
                foreach (var (relativePath, packFile) in allFiles)
                {
                    var absolutePath = Path.Combine(destinationFolder, relativePath);
                    var directory = Path.GetDirectoryName(absolutePath);
                    if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                        Directory.CreateDirectory(directory);

                    var data = packFile.DataSource.ReadData();
                    File.WriteAllBytes(absolutePath, data);
                }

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
            // Refused, e.g. already open or no game packs loaded: don't make a project that isn't loaded the editable pack
            if (_packFileService.AddContainer(systemContainer) == null)
            {
                (systemContainer as IDisposable)?.Dispose();
                return;
            }
            _packFileService.SetEditablePack(systemContainer);

        }

        /// <summary>The pack's files without a project file that was packed with them: it belongs to the project the pack was made from.</summary>
        public static Dictionary<string, PackFile> GetFilesToImport(IPackFileContainer pack)
        {
            return pack.GetAllFiles()
                .Where(x => AssetEditorProjectFile.HasProjectFileName(x.Key) == false)
                .ToDictionary(x => x.Key, x => x.Value);
        }

        /// <summary>Why the pack's files can't be written into <paramref name="destinationFolder"/>, or null. Checked before
        /// writing anything: a folder that already had files in it got them overwritten wherever the pack had the same path,
        /// a path with ".." folders in it was written outside the folder or under another path, a ":" hid a file's data inside another file,
        /// and a file standing where the pack needs a folder (issue #408) stopped the import halfway with an exception.</summary>
        public static string? FindDestinationProblem(string destinationFolder, IReadOnlyCollection<string> relativePaths)
        {
            if (Directory.Exists(destinationFolder) && Directory.EnumerateFileSystemEntries(destinationFolder).Any())
                return $"'{destinationFolder}' already has files or folders in it.\n\nCreate project from Packfile writes every file in the pack into the project folder, so pick an empty folder or make a new one.";

            var unusable = relativePaths.Where(x => PathNormalization.IsStoredAsWritten(destinationFolder, x.Replace('/', '\\')) == false).Take(10).ToList();
            if (unusable.Count > 0)
                return "The pack has files that would be written outside the project folder or under another path:\n\n  " + string.Join("\n  ", unusable);

            var files = relativePaths.Select(x => x.Replace('/', '\\').Trim('\\')).ToList();
            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                for (var folder = Path.GetDirectoryName(file); !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
                {
                    if (!folders.Add(folder))
                        break;
                }
            }

            var clashes = files.Where(folders.Contains).Take(10).ToList();
            if (clashes.Count > 0)
                return "The pack has a file and a folder with the same name, which can't both exist in a folder on disk:\n\n  " + string.Join("\n  ", clashes);

            return null;
        }
    }
}
