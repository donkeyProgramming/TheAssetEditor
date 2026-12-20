using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.Services;

namespace Shared.Core.PackFiles.Utility
{
    // Reloads a pack that another program (e.g. RPFM) saved while AE had it open
    public class PackReloader
    {
        private readonly ILogger _logger = Logging.Create<PackReloader>();
        private readonly IPackFileService _packFileService;
        private readonly IMessageDialogs _messageDialogs;
        private readonly LocalizationManager _localizationManager;

        public PackReloader(IPackFileService packFileService, IMessageDialogs messageDialogs, LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _messageDialogs = messageDialogs;
            _localizationManager = localizationManager;
        }

        // The pack changed on disk: ask before reloading an editable pack, since files deleted or renamed without saving come back
        public bool AskToReloadChangedPack(IPackFileContainer container)
        {
            var message = string.Format(_localizationManager.Get("PackReloader.ChangedOnDisk"), container.Name);
            if (_messageDialogs.ShowYesNoBox(message, _localizationManager.Get("PackReloader.Title")) != ShowMessageBoxResult.OK)
                return false;
            return Reload(container);
        }

        // The user asked for a reload: only confirm when AE has edits that aren't saved
        public bool ConfirmAndReload(IPackFileContainer container)
        {
            if (_packFileService.HasUnsavedChanges(container))
            {
                var message = string.Format(_localizationManager.Get("PackReloader.ConfirmReload"), container.Name);
                if (_messageDialogs.ShowYesNoBox(message, _localizationManager.Get("PackReloader.Title")) != ShowMessageBoxResult.OK)
                    return false;
            }
            return Reload(container);
        }

        public bool Reload(IPackFileContainer container)
        {
            try
            {
                // A pack being edited is unpacked again
                using (_messageDialogs.ShowWaitCursor())
                    _packFileService.ReloadPackContainer(container);

                if (container is PackEditingContainer packBeingEdited && packBeingEdited.LeftOutPaths.Count > 0)
                    _messageDialogs.ShowDialogBox(string.Format(_localizationManager.Get("PackEditing.LeftOut"), container.Name, PackExportService.ListPaths(packBeingEdited.LeftOutPaths)), _localizationManager.Get("PackEditing.LeftOutTitle"));
                return true;
            }
            catch (Exception e)
            {
                _logger.Here().Error(e, $"Failed to reload '{container.SystemFilePath}'");
                _messageDialogs.ShowDialogBox(string.Format(_localizationManager.Get("PackReloader.ReloadFailed"), container.Name, e.Message), _localizationManager.Get("PackReloader.Title"));
                return false;
            }
        }
    }
}
