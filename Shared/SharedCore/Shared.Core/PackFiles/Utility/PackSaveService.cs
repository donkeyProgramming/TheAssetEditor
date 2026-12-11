using Shared.Core.ErrorHandling;
using Shared.Core.Games;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace Shared.Core.PackFiles.Utility
{
    /// <summary>Saves a pack where it belongs, asking the user what it has to: where to save a pack that has no file yet,
    /// and what to do when the backup fails. Errors are shown, not thrown.</summary>
    public class PackSaveService
    {
        private readonly ILogger _logger;
        private readonly IPackFileService _packFileService;
        private readonly IStandardDialogs _standardDialogs;
        private readonly ApplicationSettingsService _applicationSettingsService;
        private readonly LocalizationManager _localizationManager;

        public PackSaveService(IPackFileService packFileService, IStandardDialogs standardDialogs, ApplicationSettingsService applicationSettingsService, LocalizationManager localizationManager, IScopedLogger scopedLogger)
        {
            _logger = scopedLogger.ForContext<PackSaveService>();
            _packFileService = packFileService;
            _standardDialogs = standardDialogs;
            _applicationSettingsService = applicationSettingsService;
            _localizationManager = localizationManager;
        }

        public void SaveEditablePack()
        {
            var pack = _packFileService.GetEditablePack();
            if (pack == null)
            {
                _logger.Here().Warning("Save requested without an editable pack selected");
                _standardDialogs.ShowDialogBox("No editable pack selected, cant save", "Error");
                return;
            }

            Save(pack);
        }

        public void Save(IPackFileContainer container)
        {
            var packDescription = container.SystemFilePath ?? container.Name;
            var systemPath = ResolveSavePath(container, packDescription);
            if (string.IsNullOrWhiteSpace(systemPath) || !ValidateSaveLocation(systemPath))
                return;

            Save(container, systemPath, packDescription);
        }

        private void Save(IPackFileContainer container, string systemPath, string packDescription)
        {
            var gameInformation = GameInformationDatabase.GetGameById(_applicationSettingsService.CurrentSettings.CurrentGame);
            var backupFailure = TrySave(container, systemPath, packDescription, ShouldKeepBackup(container), gameInformation);
            if (backupFailure == null)
                return;

            // Nothing has been written yet: the user decides whether to save without the .pack1
            var message = string.Format(_localizationManager.Get("SavePackFileContainerCommand.BackupFailed"),
                Path.GetFileName(backupFailure.PackFilePath), Path.GetFileName(backupFailure.BackupPath), backupFailure.InnerException?.Message);
            if (_standardDialogs.ShowYesNoBox(message, _localizationManager.Get("SavePackFileContainerCommand.BackupFailedTitle")) != ShowMessageBoxResult.OK)
            {
                _logger.Here().Information($"Save of '{packDescription}' cancelled after its backup failed");
                return;
            }

            TrySave(container, systemPath, packDescription, false, gameInformation);
        }

        // A .pack edited directly keeps its previous version as .pack1 on its first save. A project's
        // output pack is rebuilt from its folder, so it needs none.
        private bool ShouldKeepBackup(IPackFileContainer container)
        {
            var settings = _applicationSettingsService.CurrentSettings;
            return container.ContainerType == PackFileContainerType.Normal
                && settings.EnableDirectPackEditing
                && settings.BackupPacksOnFirstSave;
        }

        // Shows any error except a failed backup, which is returned so the user can be asked about it
        private PackBackupFailedException? TrySave(IPackFileContainer container, string systemPath, string packDescription, bool createBackup, GameInformation gameInformation)
        {
            using (_standardDialogs.ShowWaitCursor())
            {
                try
                {
                    _logger.Here().Information($"Saving pack file container '{packDescription}' to '{systemPath}'");
                    _packFileService.SavePackContainer(container, systemPath, createBackup, gameInformation);
                    _logger.Here().Information($"Saved pack file container '{packDescription}' to '{systemPath}'");
                    return null;
                }
                catch (PackBackupFailedException e)
                {
                    _logger.Here().Warning(e, $"Couldn't back up '{packDescription}' before saving it");
                    return e;
                }
                catch (Exception e)
                {
                    _logger.Here().Error(e, "Exception while saving");
                    _standardDialogs.ShowDialogBox("Error saving:\n\n" + e.Message, "Error");
                    return null;
                }
            }
        }

        private string? ResolveSavePath(IPackFileContainer container, string packDescription)
        {
            var systemPath = container.ContainerType == PackFileContainerType.SystemFolder
                ? container.PackFileSettings.SaveLocationPath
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
                container.PackFileSettings.SaveLocationPath = systemPath;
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
