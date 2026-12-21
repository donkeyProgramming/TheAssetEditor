using System.IO;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace AssetEditor.UiCommands
{
    // Pack editing: opens a .pack to be edited, which underneath unpacks it into a temporary project
    public class OpenPackForEditingCommand : IAeCommand
    {
        private readonly IPackFileService _packFileService;
        private readonly IPackFileContainerLoader _packFileContainerLoader;
        private readonly PackEditingContainerFactory _packEditingContainerFactory;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;
        private string _packPath = string.Empty;

        public OpenPackForEditingCommand(
            IPackFileService packFileService,
            IPackFileContainerLoader packFileContainerLoader,
            PackEditingContainerFactory packEditingContainerFactory,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _packFileContainerLoader = packFileContainerLoader;
            _packEditingContainerFactory = packEditingContainerFactory;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
        }

        public void Configure(string packPath)
        {
            _packPath = packPath;
        }

        public void Execute()
        {
            // The loader skips a missing file, which would give an empty pack that saves over the old path
            if (File.Exists(_packPath) == false)
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("OpenPackForEditingCommand.NotFound"), _packPath), _localizationManager.Get("OpenPackForEditingCommand.Title"));
                return;
            }

            // Checked before loading, so an open pack isn't read a second time just to be refused
            if (_packFileService.IsPackFileLoaded(_packPath))
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("OpenPackForEditingCommand.AlreadyOpen"), _packPath), _localizationManager.Get("OpenPackForEditingCommand.Title"));
                return;
            }

            // Asked for by Always edit packs directly or Open Recent, as Make Editable isn't offered on one
            if (_packFileContainerLoader.IsGamePack(_packPath))
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("OpenPackForEditingCommand.GamePack"), Path.GetFileName(_packPath)), _localizationManager.Get("OpenPackForEditingCommand.Title"));
                _packFileService.AddContainer(_packFileContainerLoader.CreateFromPackFile(PackFileContainerType.Normal, _packPath, true), false);
                return;
            }

            var pack = _packFileContainerLoader.CreateFromPackFile(PackFileContainerType.Normal, _packPath, false);

            // If it is opened read-only, the user was told why (AE can't write it back safely); it can still be browsed
            var container = _packEditingContainerFactory.Open(pack);
            if (_packFileService.AddContainer(container, container.IsReadOnly == false) == null)
                (container as IDisposable)?.Dispose();
        }
    }
}
