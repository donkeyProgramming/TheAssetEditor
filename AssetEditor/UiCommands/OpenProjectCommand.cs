using System.IO;
using System.Windows.Forms;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace AssetEditor.UiCommands
{
    public class OpenProjectCommand : IAeCommand
    {
        private const string ProjectSettingsFileName = "aeproject.json";

        private readonly IPackFileService _packFileService;
        private readonly ISystemFolderContainerFactory _systemFolderContainerFactory;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        public OpenProjectCommand(
            IPackFileService packFileService,
            ISystemFolderContainerFactory systemFolderContainerFactory,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager)
        {
            _packFileService = packFileService;
            _systemFolderContainerFactory = systemFolderContainerFactory;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
        }

        public void Execute()
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = _localizationManager.Get("OpenProjectCommand.SelectProjectFolderDescription"),
                UseDescriptionForTitle = true
            };

            if (dialog.ShowDialog() != DialogResult.OK)
                return;

            Open(dialog.SelectedPath);
        }

        public void Open(string folderPath)
        {
            if (Directory.Exists(folderPath) == false)
            {
                _standardDialogs.ShowDialogBox(
                    string.Format(_localizationManager.Get("OpenProjectCommand.NotFound"), folderPath),
                    _localizationManager.Get("OpenProjectCommand.ErrorTitle"));
                return;
            }

            // Opening a folder without the file would make it a project with default settings
            if (File.Exists(Path.Combine(folderPath, ProjectSettingsFileName)) == false)
            {
                _standardDialogs.ShowDialogBox(
                    _localizationManager.Get("OpenProjectCommand.ProjectSettingsFileMissing"),
                    _localizationManager.Get("OpenProjectCommand.ErrorTitle"));
                return;
            }

            var container = _systemFolderContainerFactory.Create(folderPath);
            // Refused, e.g. already open or no game packs loaded: don't make a project that isn't loaded the editable pack
            if (_packFileService.AddContainer(container) == null)
            {
                (container as IDisposable)?.Dispose();
                return;
            }
            _packFileService.SetEditablePack(container);
        }
    }
}
