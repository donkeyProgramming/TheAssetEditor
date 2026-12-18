using System.IO;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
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

        private readonly LocalizationManager _localizationManager;

        public ImportPackAsAsProjectCommand(
            IPackFileService packFileService,
            IPackFileContainerLoader packFileContainerLoader,
            ISystemFolderContainerFactory systemFolderContainerFactory,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _packFileContainerLoader = packFileContainerLoader;
            _systemFolderContainerFactory = systemFolderContainerFactory;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
        }

        public void Execute()
        {
            var packDialog = _standardDialogs.ShowSystemOpenFileDialog(filter: "Pack files (*.pack)|*.pack|All files (*.*)|*.*");
            if (!packDialog.Result || packDialog.FilePaths.Count == 0)
                return;

            var window = new NewPackFileWindow(_localizationManager);
            if (window.ShowDialog() != true)
                return;

            var packFilePath = packDialog.FilePaths[0];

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

            var projectFolderName = Path.GetFileName(window.SelectedFolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(projectFolderName))
                projectFolderName = Path.GetFileNameWithoutExtension(packFilePath);

            var destinationFolder = window.SelectedFolderPath;
            var outputPackPath = Path.Combine(window.SelectedOutputFolderPath, projectFolderName + ".pack");

            var packContainer = _packFileContainerLoader.CreateFromPackFile(PackFileContainerType.Normal, packFilePath, false);
            var allFiles = GetFilesToImport(packContainer);

            var problem = FindDestinationProblem(destinationFolder, allFiles.Keys.ToList());
            if (problem != null)
            {
                _standardDialogs.ShowDialogBox(problem, "Create project from Packfile");
                return;
            }

            foreach (var (relativePath, packFile) in allFiles)
            {
                var absolutePath = Path.Combine(destinationFolder, relativePath);
                var directory = Path.GetDirectoryName(absolutePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    Directory.CreateDirectory(directory);

                var data = packFile.DataSource.ReadData();
                File.WriteAllBytes(absolutePath, data);
            }

            var systemContainer = _systemFolderContainerFactory.Create(destinationFolder);

            systemContainer.PackFileSettings.SaveLocationPath = outputPackPath;
            systemContainer.PackFileSettings.EnablePackFileCorruptionDetection = window.EnablePackFileCorruptionDetection;
            systemContainer.PackFileSettings.CopyTypeAndDependencies(packContainer);
            systemContainer.SaveSettings();
            // Refused, e.g. already open or no game packs loaded: don't make a project that isn't loaded the editable pack
            if (_packFileService.AddContainer(systemContainer) == null)
            {
                (systemContainer as IDisposable)?.Dispose();
                return;
            }
            _packFileService.SetEditablePack(systemContainer);

        }

        /// <summary>The pack's files without a project settings file that was packed with them: it would be read as the new
        /// project's own settings.</summary>
        public static Dictionary<string, PackFile> GetFilesToImport(IPackFileContainer pack)
        {
            return pack.GetAllFiles()
                .Where(x => SystemFolderContainer.IsProjectSettingsFile(x.Key) == false)
                .ToDictionary(x => x.Key, x => x.Value);
        }

        /// <summary>Why the pack's files can't be written into <paramref name="destinationFolder"/>, or null. Checked before
        /// writing anything: a folder that already had files in it got them overwritten wherever the pack had the same path,
        /// a path with ".." folders in it was written outside the folder, and a file standing where the pack needs a folder (issue #408) stopped the import halfway with an exception.</summary>
        public static string? FindDestinationProblem(string destinationFolder, IReadOnlyCollection<string> relativePaths)
        {
            if (Directory.Exists(destinationFolder) && Directory.EnumerateFileSystemEntries(destinationFolder).Any())
                return $"'{destinationFolder}' already has files or folders in it.\n\nCreate project from Packfile writes every file in the pack into the project folder, so pick an empty folder or make a new one.";

            var outside = relativePaths.Where(x => PathNormalization.IsInsideFolder(destinationFolder, x) == false).Take(10).ToList();
            if (outside.Count > 0)
                return "The pack has files that would be written outside the project folder:\n\n  " + string.Join("\n  ", outside);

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
