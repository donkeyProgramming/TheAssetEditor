using System.IO;
using System.Text;
using Shared.Core.Services;

namespace Editors.KitbasherEditor.Services.SceneSaving.Lod
{
    /// <summary>The save dialog's Save/Load LOD settings buttons: pick a file on disk and write or read a <see cref="LodSettingsFile"/>.</summary>
    public class LodSettingsFileService
    {
        const string Filter = "LOD settings (*.lodsettings.json)|*.lodsettings.json|JSON files (*.json)|*.json|All files|*.*";

        private readonly IStandardDialogs _standardDialogs;
        private readonly IFileSystemAccess _fileSystemAccess;
        private readonly LocalizationManager _localizationManager;

        public LodSettingsFileService(IStandardDialogs standardDialogs, IFileSystemAccess fileSystemAccess, LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _fileSystemAccess = fileSystemAccess;
            _localizationManager = localizationManager;
        }

        public void Save(GeometrySaveSettings settings)
        {
            var result = _standardDialogs.ShowSystemSaveFileDialog("lod_settings.lodsettings.json", Filter, ".json");
            if (result.Result == false || string.IsNullOrWhiteSpace(result.FilePath))
                return;

            var json = LodSettingsFile.FromSettings(settings).ToJson();
            try
            {
                _fileSystemAccess.FileWriteAllBytes(result.FilePath, Encoding.UTF8.GetBytes(json));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowError("KitbashTool.SaveDialog.LodSettingsSaveFailed", e.Message);
            }
        }

        /// <summary>Returns true when <paramref name="settings"/> now holds the picked file's LOD settings.</summary>
        public bool Load(GeometrySaveSettings settings)
        {
            var result = _standardDialogs.ShowSystemOpenFileDialog(false, Filter);
            if (result.Result == false || result.FilePaths.Count == 0)
                return false;

            string json;
            try
            {
                json = Encoding.UTF8.GetString(_fileSystemAccess.FileReadAllBytes(result.FilePaths[0]));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ShowError("KitbashTool.SaveDialog.LodSettingsLoadFailed", e.Message);
                return false;
            }

            var file = LodSettingsFile.TryParse(json, out var error);
            if (file == null)
            {
                ShowError("KitbashTool.SaveDialog.LodSettingsLoadFailed", error);
                return false;
            }

            file.ApplyTo(settings);
            return true;
        }

        void ShowError(string key, string detail) =>
            _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get(key), detail), _localizationManager.Get("Dialog.ErrorTitle"));
    }
}
