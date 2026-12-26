using Editors.GltfImportExport.Importing.Importers.GltfToRmv;
using Shared.Core.DevConfig;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.Settings;

namespace Editors.GltfImportExport.DevConfig
{
    public class Import_Karl : IDeveloperConfiguration
    {
        private readonly IPackFileService _packFileService;
        private readonly GltfImporter _importer;

        public Import_Karl(IPackFileService packFileService, GltfImporter exporter)
        {
            _packFileService = packFileService;
            _importer = exporter;
        }

        public void OpenFileOnLoad()
        {
            // For testing importing without going through the UI
            // 80% import/export debugging uses these
        }

        public void OverrideSettings(ApplicationSettings currentSettings)
        {
            currentSettings.LoadCaPacksByDefault = true;
            currentSettings.ActiveGame = Game.Warhammer3;
        }
    }
}
