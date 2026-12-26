using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.GameFormats.RigidModel;

namespace Editors.KitbasherEditor.Services.SceneSaving
{
    public record SaveResult(bool Status, string? GeneratedMeshPath, RmvFile? GeneratedMesh, string? GeneratedMaterialPath, string? GeneratedMaterialContent);

    public class SaveService
    {
        private readonly IPackFileService _packFileService;
        private readonly IEventHub _eventHub;
        private readonly GeometryStrategyProvider _geometryStrategyProvider;
        private readonly LodStrategyProvider _lodStrategyProvider;
        private readonly MaterialStrategyProvider _materialStrategyProvider;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        public SaveService(IPackFileService packFileService,
            IEventHub eventHub,
            GeometryStrategyProvider geometryStrategyProvider,
            LodStrategyProvider lodStrategyProvider,
            MaterialStrategyProvider materialStrategyProvider,
            IStandardDialogs standardDialogs,
            LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _packFileService = packFileService;
            _eventHub = eventHub;
            _geometryStrategyProvider = geometryStrategyProvider;
            _lodStrategyProvider = lodStrategyProvider;
            _materialStrategyProvider = materialStrategyProvider;
        }

        public SaveResult Save(MainEditableNode mainNode, GeometrySaveSettings settings)
        {
            if (_packFileService.GetActiveContainer() == null)
            {
                _standardDialogs.ShowDialogBox(_localizationManager.Get("Dialog.NoActivePackOrProject"), _localizationManager.Get("Dialog.ErrorTitle"));
                return new SaveResult(false, null, null, null, null);
            }

            if (mainNode.GetLodNodes().Count == 0)
            {
                _standardDialogs.ShowDialogBox(_localizationManager.Get("KitbasherTool.NothingToSave"), _localizationManager.Get("Dialog.ErrorTitle"));
                return new SaveResult(false, null, null, null, null);
            }

            if (settings.HasOutput == false)
            {
                _standardDialogs.ShowDialogBox(_localizationManager.Get("KitbasherTool.NoOutputFormat"), _localizationManager.Get("Dialog.ErrorTitle"));
                return new SaveResult(false, null, null, null, null);
            }

            var outputPath = settings.OutputName;
            _lodStrategyProvider.GetStrategy(settings.LodGenerationMethod).Generate(mainNode, settings.LodSettingsPerLod);


            var lods = mainNode.GetLodNodes();
            foreach (var lod in lods)
            {
                var meshesInLod = lod.GetAllModels(settings.OnlySaveVisible);
                foreach (var mesh in meshesInLod)
                    MeshBuilderService.NormalizeBoneWeights(mesh.Geometry);
            }

            var generatedRmvFile = _geometryStrategyProvider.GetStrategy(settings.GeometryOutputType).Generate(mainNode, settings);
            var isMeshSaved = generatedRmvFile != null || settings.GeometryOutputType == GeometryStrategy.None;
            if (isMeshSaved == false)
                return new SaveResult(false, null, null, null, null);

            var materialResult = _materialStrategyProvider.GetStrategy(settings.MaterialOutputType).Generate(mainNode, outputPath, settings.OnlySaveVisible, settings.RegenerateMaterials);
            if (materialResult.Result == false)
                return new SaveResult(false, outputPath, generatedRmvFile, null, null);
            settings.RegenerateMaterials = false;

            // Only now: this marks the tab as saved, so it closes without asking
            _eventHub.Publish(new ScopedFileSavedEvent() { NewPath = outputPath });

            return new SaveResult(true, outputPath, generatedRmvFile, materialResult.GeneratedFilePath, materialResult.Content);
        }

        public List<GeometryStrategyInformation> GetGeometryStrategies() => _geometryStrategyProvider.GetStrategies();
        public List<MaterialStrategyInformation> GetMaterialStrategies() => _materialStrategyProvider.GetStrategies();
        public List<LodStrategyInformation> GetLodStrategies() => _lodStrategyProvider.GetStrategies();
    }
}
