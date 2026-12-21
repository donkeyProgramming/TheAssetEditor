using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace AssetEditor.UiCommands
{
    // Pack editing: a new, empty pack, which its first save asks where to put
    public class CreateNewPackCommand : IAeCommand
    {
        private readonly IPackFileService _packFileService;
        private readonly PackEditingContainerFactory _packEditingContainerFactory;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        public CreateNewPackCommand(
            IPackFileService packFileService,
            PackEditingContainerFactory packEditingContainerFactory,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _packEditingContainerFactory = packEditingContainerFactory;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
        }

        public void Execute()
        {
            var input = _standardDialogs.ShowTextInputDialog(_localizationManager.Get("CreateNewPackCommand.Title"));
            if (input.Result == false)
                return;

            var name = input.Text?.Trim() ?? string.Empty;
            if (name.EndsWith(".pack", StringComparison.OrdinalIgnoreCase))
                name = name[..^".pack".Length].Trim();

            // The name is also the temporary folder's
            if (PathNormalization.IsValidName(name) == false)
            {
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("CreateNewPackCommand.InvalidName"), input.Text), _localizationManager.Get("CreateNewPackCommand.Title"));
                return;
            }

            var container = _packEditingContainerFactory.CreateNew(name);
            if (_packFileService.AddContainer(container, true) == null)
                container.Dispose();
        }
    }
}
