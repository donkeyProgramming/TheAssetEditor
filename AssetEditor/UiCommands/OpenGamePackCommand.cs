using System.Linq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Ui.Common;
namespace AssetEditor.UiCommands
{
    internal class OpenGamePackCommand : IAeCommand
    {
        private readonly IPackFileService _packFileService;
        private readonly IPackFileContainerLoader _packFileContainerLoader;
        private readonly ApplicationSettingsService _applicationSettingsService;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;
        private Game _game;

        public OpenGamePackCommand(IPackFileService packFileService, IPackFileContainerLoader packFileContainerLoader, ApplicationSettingsService applicationSettingsService,
            IStandardDialogs standardDialogs, LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _packFileContainerLoader = packFileContainerLoader;
            _applicationSettingsService = applicationSettingsService;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
        }


        public void Configure(Game game)
        {
            GameInformationDatabase.GetGameById(game);
            _game = game;
        }

        public void Execute()
        {
            var gameInformation = GameInformationDatabase.GetGameById(_game);
            var settingsService = _applicationSettingsService;
            var settings = settingsService.CurrentSettings;
            var gamePath = settings.GameDirectories.FirstOrDefault(x => x.Game == gameInformation.Game);

            if (gamePath == null || string.IsNullOrWhiteSpace(gamePath.Path))
            {
                ShowError("OpenGamePackCommand.NoPath", GameInformationDatabase.GetGameById(_game).DisplayName);
                return;
            }

            var isAlreadyLoaded = _packFileService.GetAllPackfileContainers()
                .Any(container => container.IsCaPackFile && container.PackFileSettings.GameVersion == gameInformation.Game);
            if (isAlreadyLoaded)
            {
                ShowError("OpenGamePackCommand.AlreadyLoaded", gameInformation.DisplayName);
                return;
            }

            using (new WaitCursor())
            {
                var res = _packFileContainerLoader.CreateFromGame(PackFileContainerType.Database, gameInformation.Game);
                if (res == null)
                {
                    ShowError("OpenGamePackCommand.LoadFailed", gamePath.Path);
                    return;
                }
                _packFileService.AddContainer(res);
            }
        }

        void ShowError(string key, string argument) =>
            _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get(key), argument), _localizationManager.Get("Dialog.ErrorTitle"));
    }
}
