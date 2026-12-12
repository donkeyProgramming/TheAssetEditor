using System.Windows.Forms.Design;
using Editors.GltfImportExport.Importing.Importers.GltfToRmv;
using Shared.Core.DevConfig;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.GameFormats;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.LodHeader;
using SharpGLTF.Schema2;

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
            currentSettings.CurrentGame = Game.Warhammer3;
        }
    }
}
