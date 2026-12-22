using Shared.Core.ErrorHandling;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace Shared.Core.PackFiles.Utility
{
    /// <summary>Saves a pack where it belongs, asking the user where to save a pack that has no file yet. Errors are
    /// shown, not thrown.</summary>
    public class PackSaveService
    {
        private readonly ILogger _logger;
        private readonly IPackFileService _packFileService;
        private readonly IStandardDialogs _standardDialogs;

        public PackSaveService(IPackFileService packFileService, IStandardDialogs standardDialogs, IScopedLogger scopedLogger)
        {
            _logger = scopedLogger.ForContext<PackSaveService>();
            _packFileService = packFileService;
            _standardDialogs = standardDialogs;
        }

        public IPackFileContainer? ActivePack => _packFileService.GetActiveContainer() is { ContainerType: PackFileContainerType.Normal } pack ? pack : null;

        public IPackFileContainer? ActiveProject => _packFileService.GetActiveContainer() is { ContainerType: PackFileContainerType.SystemFolder } project ? project : null;

        public bool HasUnsavedChanges(IPackFileContainer? pack) => pack != null && _packFileService.HasUnsavedChanges(pack);

        public void SaveActivePack()
        {
            var pack = ActivePack;
            if (pack != null)
                Save(pack);
            else
                _logger.Here().Warning("Save requested without an active pack");
        }

        public void SaveActivePackAs()
        {
            var pack = ActivePack;
            if (pack != null)
                SaveAs(pack);
            else
                _logger.Here().Warning("Save As requested without an active pack");
        }

        // A project's files are already in its folder, building writes its output pack
        public void BuildPackForActiveProject()
        {
            var project = ActiveProject;
            if (project != null)
                BuildPack(project);
            else
                _logger.Here().Warning("Build requested without an active project");
        }

        public void BuildPacksForAllProjects()
        {
            foreach (var project in _packFileService.GetProjects())
                BuildPack(project);
        }

        public void SaveAllPacks()
        {
            foreach (var pack in _packFileService.GetUnsavedPacks())
                Save(pack);
        }

        /// <summary>Saves a pack to its file, asking where when it has none yet.</summary>
        public void Save(IPackFileContainer pack) => WritePack(pack);

        /// <summary>Builds a project's output pack from its folder, where the project's settings put it, asking where
        /// when they don't say.</summary>
        public void BuildPack(IPackFileContainer project) => WritePack(project);

        private void WritePack(IPackFileContainer container)
        {
            var packDescription = container.SystemFilePath ?? container.Name;
            var systemPath = ResolveSavePath(container, packDescription);
            if (string.IsNullOrWhiteSpace(systemPath) || !ValidateSaveLocation(systemPath))
                return;

            TrySave(container, systemPath, packDescription);
        }

        /// <summary>Saves the pack to a file the user picks in the Windows Save dialog. A pack then works on that file.</summary>
        public void SaveAs(IPackFileContainer container)
        {
            var packDescription = container.SystemFilePath ?? container.Name;
            var saveDialogResult = _standardDialogs.ShowSystemSaveFileDialog(container.Name, "PackFile | *.pack", "pack");
            if (!saveDialogResult.Result || string.IsNullOrWhiteSpace(saveDialogResult.FilePath))
            {
                _logger.Here().Information($"Save As cancelled for pack file container '{packDescription}'");
                return;
            }

            var systemPath = Path.ChangeExtension(saveDialogResult.FilePath, ".pack");
            if (!ValidateSaveLocation(systemPath))
                return;

            TrySave(container, systemPath, packDescription);
        }

        private void TrySave(IPackFileContainer container, string systemPath, string packDescription)
        {
            using (_standardDialogs.ShowWaitCursor())
            {
                try
                {
                    _logger.Here().Information($"Saving pack file container '{packDescription}' to '{systemPath}'");
                    _packFileService.SavePackContainer(container, systemPath);
                    _logger.Here().Information($"Saved pack file container '{packDescription}' to '{systemPath}'");
                }
                catch (Exception e)
                {
                    _logger.Here().Error(e, "Exception while saving");
                    _standardDialogs.ShowDialogBox("Error saving:\n\n" + e.Message, "Error");
                }
            }
        }

        private string? ResolveSavePath(IPackFileContainer container, string packDescription)
        {
            var systemPath = container.ContainerType == PackFileContainerType.SystemFolder
                ? container.PackFileSettings.OutputPath
                : container.SystemFilePath;

            if (!string.IsNullOrWhiteSpace(systemPath))
                return Path.ChangeExtension(systemPath, ".pack");

            var saveDialogResult = _standardDialogs.ShowSystemSaveFileDialog(container.Name, "PackFile | *.pack", "pack");
            if (!saveDialogResult.Result || string.IsNullOrWhiteSpace(saveDialogResult.FilePath))
            {
                _logger.Here().Information($"Save cancelled for pack file container '{packDescription}'");
                return null;
            }

            systemPath = Path.ChangeExtension(saveDialogResult.FilePath, ".pack");
            if (container.ContainerType == PackFileContainerType.SystemFolder)
            {
                container.PackFileSettings.OutputPath = systemPath;
                container.SaveSettings();
            }

            return systemPath;
        }

        private bool ValidateSaveLocation(string systemPath)
        {
            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(systemPath);
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                _standardDialogs.ShowDialogBox($"Invalid packfile output location:\n\n{systemPath}", "Error");
                return false;
            }

            var directoryPath = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            {
                _standardDialogs.ShowDialogBox($"Packfile output folder does not exist:\n\n{directoryPath}", "Error");
                return false;
            }

            return true;
        }
    }
}
