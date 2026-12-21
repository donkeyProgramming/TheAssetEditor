using Shared.Core.Events;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace AssetEditor.UiCommands
{
    /// <summary>Opens a pack, from File ▸ Open Pack or from Windows: read-only, or ready to edit when Settings says to always
    /// edit packs directly. One of the game's own packs always opens read-only.</summary>
    public class OpenPackCommand : IAeCommand
    {
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly IStandardDialogs _standardDialogs;
        private readonly IPackFileContainerLoader _packFileContainerLoader;
        private readonly ApplicationSettingsService _settingsService;

        public OpenPackCommand(IUiCommandFactory uiCommandFactory, IStandardDialogs standardDialogs, IPackFileContainerLoader packFileContainerLoader, ApplicationSettingsService settingsService)
        {
            _uiCommandFactory = uiCommandFactory;
            _standardDialogs = standardDialogs;
            _packFileContainerLoader = packFileContainerLoader;
            _settingsService = settingsService;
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
            if (_settingsService.CurrentSettings.AlwaysEditPacksDirectly && _packFileContainerLoader.IsGamePack(packPath) == false)
                _uiCommandFactory.Create<OpenPackForEditingCommand>(x => x.Configure(packPath)).Execute();
            else
                _uiCommandFactory.Create<ImportReferencePackCommand>(x => x.Configure(packPath)).Execute();
        }
    }
}
