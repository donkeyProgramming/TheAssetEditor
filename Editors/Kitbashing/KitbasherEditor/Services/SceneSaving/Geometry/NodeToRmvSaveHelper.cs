using System.Text;
using GameWorld.Core.Animation;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.Rendering.Materials.Serialization;
using GameWorld.Core.Rendering.Materials.Shaders;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.LodHeader;
using Shared.GameFormats.RigidModel.Types;

namespace Editors.KitbasherEditor.Services.SceneSaving.Geometry
{
    public class NodeToRmvSaveHelper
    {
        private readonly ILogger _logger;
        private readonly IFileSaveService _packFileSaveService;
        private readonly MeshBuilderService _meshBuilderService;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;
       
        public NodeToRmvSaveHelper(IFileSaveService packFileSaveService, MeshBuilderService meshBuilderService, IScopedLogger scopedLogger, IStandardDialogs standardDialogs, LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _logger = scopedLogger.ForContext<NodeToRmvSaveHelper>();
            _packFileSaveService = packFileSaveService;
            _meshBuilderService = meshBuilderService;
        }

        public RmvFile? Save(string outputPath, Rmv2ModelNode mainNode, GameSkeleton? skeleton, RmvVersionEnum rmvVersionEnum, GeometrySaveSettings saveSettings)
        {
            try
            {
                var rmvFile = Generate(mainNode, rmvVersionEnum, skeleton, saveSettings);
                var bytes = ModelFactory.Create().Save(rmvFile);
                _logger.Here().Information($"Model generated correctly");

                _packFileSaveService.Save(outputPath, bytes, false);

                return rmvFile;
            }
            catch (Exception e)
            {
                _logger.Here().Error("Error saving model - " + e.ToString());
                _standardDialogs.ShowDialogBox(string.Format(_localizationManager.Get("KitbasherTool.SaveFailed"), e.Message), _localizationManager.Get("Dialog.ErrorTitle"));

                return null;
            }
        }

        /// <summary>The model file for <paramref name="modelNode"/>, without saving it anywhere.</summary>
        public RmvFile Generate(Rmv2ModelNode modelNode, RmvVersionEnum version, GameSkeleton? skeleton, GeometrySaveSettings saveSettings)
        {
            _logger.Here().Information($"Starting to save model. Skeleton = {skeleton}, Version = {version}");

            var lodCount = (uint)modelNode.Children.Count;
            if (saveSettings.LodSettingsPerLod.Count != lodCount )
                throw new Exception($"Error computer number of lods. LodCount:{lodCount}, SaveSettings.LodSettingsPerLod.Count{saveSettings.LodSettingsPerLod.Count}");

            var rmvFile = new RmvFile()
            {
                Header = new RmvFileHeader()
                {
                    _fileType = Encoding.ASCII.GetBytes("RMV2"),
                    SkeletonName = skeleton?.SkeletonName ?? MeshSkeletonName(modelNode, saveSettings.OnlySaveVisible),
                    Version = version,
                    LodCount = lodCount
                },
                ModelList = new RmvModel[lodCount][],
                LodHeaders = CreateLodHeaders(lodCount, saveSettings.LodSettingsPerLod, version)
            };

            // Create all the meshes
            for (var lodIndex = 0; lodIndex < lodCount; lodIndex++)
            {
                var meshes = modelNode.GetMeshesInLod(lodIndex, saveSettings.OnlySaveVisible);
                rmvFile.ModelList[lodIndex] = new RmvModel[meshes.Count];
                for (var meshIndex = 0; meshIndex < meshes.Count; meshIndex++)
                {
                    var modelname = meshes[meshIndex].Name;
                    rmvFile.ModelList[lodIndex][meshIndex] = CreateRmvModel(modelname, meshes[meshIndex].PivotPoint, meshes[meshIndex].Material, meshes[meshIndex].Geometry, skeleton, saveSettings.AttachmentPoints, meshes[meshIndex].AnimationMatrixOverride, lodIndex, meshIndex);
                }
            }

            // Update data in the header and reCalc offset
            rmvFile.RecalculateOffsets();

            return rmvFile;
        }

        // With no skeleton loaded, as when the model's skeleton file isn't in the packs, the meshes still carry the
        // name they were loaded with. Kept when they all agree, so the saved model doesn't lose it.
        static string MeshSkeletonName(Rmv2ModelNode modelNode, bool onlyVisible)
        {
            var names = Enumerable.Range(0, modelNode.Children.Count)
                .SelectMany(lod => modelNode.GetMeshesInLod(lod, onlyVisible))
                .Select(x => x.Geometry.SkeletonName)
                .Where(x => string.IsNullOrWhiteSpace(x) == false)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return names.Count == 1 ? names[0] : "";
        }

        RmvModel CreateRmvModel(string modelName, Vector3 pivotPoint, CapabilityMaterial capabilityMaterial, MeshObject geometry, GameSkeleton? skeleton, List<RmvAttachmentPoint> attachmentPoints, int animationMatrixOverride, int lodIndex, int meshId)
        {
            var newRmvMaterial = new MaterialToRmvSerializer().CreateMaterialFromCapabilityMaterial(capabilityMaterial);
            newRmvMaterial.UpdateInternalState(geometry.VertexFormat);
            newRmvMaterial.PivotPoint = pivotPoint;
            newRmvMaterial.ModelName = modelName;

            var newModel = new RmvModel()
            {
                CommonHeader = RmvCommonHeader.CreateDefault(),
                Material = newRmvMaterial,
                Mesh = _meshBuilderService.CreateRmvMeshFromGeometry(geometry, lodIndex, meshId, modelName)
            };

            // CA's bounding box is in model space, so it includes the pivot
            var boundingBox = geometry.BoundingBox;
            newModel.UpdateBoundingBox(new BoundingBox(boundingBox.Min + pivotPoint, boundingBox.Max + pivotPoint));
            newModel.UpdateModelTypeFlag(newModel.Material.MaterialId);

     
            newModel.Material.EnrichDataBeforeSaving(attachmentPoints, animationMatrixOverride);
            

            return newModel;
        }

        static RmvLodHeader[] CreateLodHeaders(uint expectedLodCount, List<LodGenerationSettings> lodSettingsPerLod, RmvVersionEnum version)
        {
            var factory = LodHeaderFactory.Create();
            var output = new RmvLodHeader[expectedLodCount];
            
            for (var i = 0; i < expectedLodCount; i++)
                output[i] = factory.CreateEmpty(version, lodSettingsPerLod[i].CameraDistance, (uint)i, lodSettingsPerLod[i].QualityLvl);
            

            return output;
        }
    }
}
