using System.IO;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace AssetEditor.UiCommands
{
    // Direct pack editing: opens a .pack to be edited, which underneath unpacks it into a temporary project
    public class OpenPackForEditingCommand : IAeCommand
    {
        private readonly IPackFileService _packFileService;
        private readonly IPackFileContainerLoader _packFileContainerLoader;
        private readonly PackEditingContainerFactory _packEditingContainerFactory;
        private readonly IStandardDialogs _standardDialogs;
        private readonly ApplicationSettingsService _settingsService;
        private readonly LocalizationManager _localizationManager;

        public OpenPackForEditingCommand(
            IPackFileService packFileService,
            IPackFileContainerLoader packFileContainerLoader,
            PackEditingContainerFactory packEditingContainerFactory,
            IStandardDialogs standardDialogs,
            ApplicationSettingsService settingsService,
            LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _packFileContainerLoader = packFileContainerLoader;
            _packEditingContainerFactory = packEditingContainerFactory;
            _standardDialogs = standardDialogs;
            _settingsService = settingsService;
            _localizationManager = localizationManager;
        }

        public void Execute()
        {
            var dialog = _standardDialogs.ShowSystemOpenFileDialog(filter: "Pack files (*.pack)|*.pack|All files (*.*)|*.*");
            if (dialog.Result == false || dialog.FilePaths.Count == 0)
                return;

            Open(dialog.FilePaths[0]);
        }

        public void Open(string packPath)
        {
            if (_settingsService.CurrentSettings.EnableDirectPackEditing == false)
                return;

            // The loader skips a missing file, which would give an empty pack that saves over the old path
            if (File.Exists(packPath) == false)
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("OpenPackForEditingCommand.NotFound"), packPath), _localizationManager.Get("OpenPackForEditingCommand.Title"));
                return;
            }

            // Checked before loading, so an open pack isn't read a second time just to be refused
            if (_packFileService.IsPackFileLoaded(packPath))
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("OpenPackForEditingCommand.AlreadyOpen"), packPath), _localizationManager.Get("OpenPackForEditingCommand.Title"));
                return;
            }

            var pack = _packFileContainerLoader.CreateFromPackFile(PackFileContainerType.Normal, packPath, false);

            // If it is opened read-only, the user was told why (AE can't write it back safely); it can still be browsed
            var container = _packEditingContainerFactory.Open(pack);
            if (_packFileService.AddContainer(container, container.IsReadOnly == false) == null)
                (container as IDisposable)?.Dispose();
        }
    }
}
