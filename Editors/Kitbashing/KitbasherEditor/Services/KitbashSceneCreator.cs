using System.IO;
using Editors.KitbasherEditor.Core.RootScene;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;

namespace Editors.KitbasherEditor.Services
{
    public class KitbashSceneCreator
    {
        private readonly ILogger _logger;
        private readonly IPackFileService _packFileService;
        private readonly ApplicationSettingsService _settingsService;
        private readonly KitbasherRootScene _kitbasherRootScene;
        private readonly ComplexMeshLoader _complexMeshLoader;
        private readonly SceneManager _sceneManager;
        private readonly Rmv2ModelNodeLoader _rmv2ModelNodeLoader;
        private readonly IModelAssetResolver _modelAssetResolver;
        private readonly GeometrySaveSettings _saveSettings;
        private readonly IStandardDialogs _standardDialogs;
        private readonly KitbashSettings _kitbashSettings;

        public KitbashSceneCreator(
            ApplicationSettingsService settingsService,
            KitbasherRootScene kitbasherRootScene,
            ComplexMeshLoader complexMeshLoader,
            SceneManager sceneManager,
            IPackFileService packFileService,
            Rmv2ModelNodeLoader rmv2ModelNodeLoader,
            GeometrySaveSettings saveSettings,
            IScopedLogger scopedLogger,
            IStandardDialogs standardDialogs,
            KitbashSettings kitbashSettings,
            IModelAssetResolver? modelAssetResolver = null)
        {
            _logger = scopedLogger.ForContext<KitbashSceneCreator>();
            _standardDialogs = standardDialogs;
            _packFileService = packFileService;
            _settingsService = settingsService;
            _kitbasherRootScene = kitbasherRootScene;
            _complexMeshLoader = complexMeshLoader;
            _sceneManager = sceneManager;
            _rmv2ModelNodeLoader = rmv2ModelNodeLoader;
            _saveSettings = saveSettings;
            _kitbashSettings = kitbashSettings;
            // A new model starts from the save choices and LOD setup last saved with for this game
            kitbashSettings.ApplyDefaults(saveSettings, settingsService.CurrentSettings.CurrentGame);
            kitbashSettings.GetLodSetup(settingsService.CurrentSettings.CurrentGame)?.ApplyTo(saveSettings);
            _modelAssetResolver = modelAssetResolver ?? new ModelAssetResolver(packFileService);
        }

        // The skeleton, editable model and reference group every Kitbash scene has. A tab opened from the Tools menu
        // has no model yet, so it gets them before any file is loaded, and loading a model later reuses them.
        public void EnsureSceneNodes()
        {
            if (_sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel) == null)
            {
                var skeletonNode = _sceneManager.RootNode.AddObject(new SkeletonNode(null) { IsLockable = false });
                _sceneManager.RootNode.AddObject(new MainEditableNode(SpecialNodes.EditableModel, skeletonNode, _packFileService));
            }

            if (_sceneManager.GetNodeByName<GroupNode>(SpecialNodes.ReferenceMeshs) == null)
                _sceneManager.RootNode.AddObject(new GroupNode(SpecialNodes.ReferenceMeshs) { IsEditable = false, IsLockable = false });
        }

        public void CreateFromPackFile(PackFile file)
        {
            EnsureSceneNodes();
            var mainNode = _sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel);

            // Load the opened model
            var modelFullPath = _packFileService.GetFullPath(file);
            var extension = Path.GetExtension(modelFullPath).ToLower();

            if (extension == ".variantmeshdefinition")
            {
                LoadReference(file);

                var openedFilePath = _packFileService.GetFullPath(file);
                var openedFileDirectory = Path.GetDirectoryName(openedFilePath);
                if (string.IsNullOrEmpty(openedFileDirectory) == false)
                    _saveSettings.OutputName = openedFileDirectory + "\\";
                _saveSettings.OutputName += Path.GetFileNameWithoutExtension(openedFilePath) + ".rigid_model_v2";
                return;
            }

            var resolvedAsset = _modelAssetResolver.Resolve(file);
            var rmv = resolvedAsset.Model;
            var geometryFullPath = _packFileService.GetFullPath(resolvedAsset.GeometryFile);
            var lodNodes = _rmv2ModelNodeLoader.CreateModelNodesFromAsset(resolvedAsset, geometryFullPath, false);
            foreach (var lodNode in lodNodes)
            {
                SceneNodeHelper
                    .GetChildrenOfType<Rmv2MeshNode>(lodNode)
                    .ForEach(x=>x.AnimationPlayer = _kitbasherRootScene.Player);
            }
            
            mainNode.Children.Clear();
            foreach(var lodNode in lodNodes)
                mainNode.AddObject(lodNode);

            WarnAboutMeshesLostOnSave(rmv, lodNodes, geometryFullPath);

            _kitbasherRootScene.SetSkeletonFromName(rmv.Header.SkeletonName);
            WarnAboutMissingSkeleton(rmv.Header.SkeletonName, geometryFullPath);

            var attachmentPointList = GetAttachmentPointsFromFirstModel(rmv);
            mainNode.SetAttachmentPoints(attachmentPointList, true);

            var fullPath = _packFileService.GetFullPath(file);
            var dirPath = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(dirPath) == false)
                _saveSettings.OutputName = dirPath + "\\";
            _saveSettings.OutputName+= Path.GetFileNameWithoutExtension(fullPath) + ".rigid_model_v2";

            // A save that keeps the model's LODs needs the model's own LOD settings
            var keepsModelLods = _saveSettings.LodGenerationMethod == LodStrategy.NoLodGeneration;
            var rememberedLodSetup = keepsModelLods ? null : _kitbashSettings.GetLodSetup(_settingsService.CurrentSettings.CurrentGame);
            _saveSettings.InitializeLodSettings(rmv.LodHeaders, rememberedLodSetup);
        }

        // Saving writes the skeleton name of the scene, so a skeleton that could not be loaded leaves the saved model without one
        void WarnAboutMissingSkeleton(string skeletonName, string modelFullPath)
        {
            if (string.IsNullOrWhiteSpace(skeletonName) || _kitbasherRootScene.Skeleton != null)
                return;

            var message = $"The skeleton '{skeletonName}' of {Path.GetFileName(modelFullPath)} could not be loaded, so the model is opened without one.\n\nA model saved from here will have no skeleton name, and other tools may refuse to open it.";
            _logger.Here().Warning(message);
            _standardDialogs.ShowDialogBox(message, "Skeleton not loaded");
        }

        // Saving rebuilds the file from the scene as plain weighted meshes, dropping what the scene skipped, any physics data and any special vertex layout
        void WarnAboutMeshesLostOnSave(RmvFile rmv, List<Rmv2LodNode> lodNodes, string modelFullPath)
        {
            var message = BuildLostMeshesMessage(rmv, lodNodes, modelFullPath);
            if (message == null)
                return;

            _logger.Here().Warning(message);
            _standardDialogs.ShowDialogBox(message, "Model not fully supported");
        }

        // Null when the scene shows every mesh of the model and the save keeps all of its data
        public static string? BuildLostMeshesMessage(RmvFile rmv, IReadOnlyList<Rmv2LodNode> lodNodes, string modelFullPath)
        {
            var loadedMeshes = lodNodes.SelectMany(lodNode => SceneNodeHelper.GetChildrenOfType<Rmv2MeshNode>(lodNode)).ToList();
            var skippedModels = rmv.ModelList
                .SelectMany((lod, lodIndex) => lod.Select((model, meshIndex) => (lodIndex, meshIndex, model)))
                .Where(entry => Rmv2ModelNodeLoader.CanShowInScene(entry.model) == false)
                .ToList();
            var physicsCount = loadedMeshes.Count(x => ModelMaterialEnumHelper.HasPhysicsBlock(x.RmvMaterial.MaterialId));
            var layoutMeshes = rmv.ModelList
                .SelectMany((lod, lodIndex) => lod.Select((model, meshIndex) => (lodIndex, meshIndex, model)))
                .Where(entry => Rmv2ModelNodeLoader.CanShowInScene(entry.model) && entry.model.Mesh.VertexLayout != null)
                .ToList();
            if (skippedModels.Count == 0 && physicsCount == 0 && layoutMeshes.Count == 0)
                return null;

            var message = $"{Path.GetFileName(modelFullPath)} contains meshes the Kitbash editor can not save:\n";
            if (skippedModels.Count > 0)
            {
                message += "\n- Unloaded mesh types:";

                var groupedSkippedModels = skippedModels
                    .GroupBy(entry =>
                    {
                        if (entry.model.Material is not WeightedMaterial)
                            return $"non-weighted {entry.model.Material.MaterialId} material ({entry.model.Material.GetType().Name})";
                        if (entry.model.Mesh.VertexList.Length == 0)
                            return "weighted mesh with no decoded vertices";
                        return "weighted mesh with an alternate/unsupported vertex layout";
                    })
                    .OrderBy(group => group.Key);

                foreach (var group in groupedSkippedModels)
                    message += $"\n  - {group.Count()} × {group.Key} (LOD/mesh: {string.Join(", ", group.Select(entry => $"{entry.lodIndex}/{entry.meshIndex}"))})";

                message += "\n  These meshes are not loaded and will be missing from the saved file.";
            }
            if (physicsCount > 0)
                message += $"\n- {physicsCount} cloth, collision or rope mesh(es) will be saved as ordinary weighted meshes without their physics data.";
            if (layoutMeshes.Count > 0)
                message += $"\n- {layoutMeshes.Count} mesh(es) with a special vertex layout (LOD/mesh: {string.Join(", ", layoutMeshes.Select(entry => $"{entry.lodIndex}/{entry.meshIndex}"))}) will be saved as ordinary meshes, which changes their vertex format and loses the extra vertex data.";
            message += "\n\nSave under a new name if you need to keep the original.";

            return message;
        }

        List<RmvAttachmentPoint> GetAttachmentPointsFromFirstModel(RmvFile file)
        {
            var firstMesh = file.ModelList.FirstOrDefault()?.FirstOrDefault();
            if (firstMesh == null)
                return [];

            if (firstMesh.Material is not WeightedMaterial material)
                return [];

            return material.AttachmentPointParams;
        }

        public void LoadReference(PackFile file)
        {
            _logger.Here().Information($"Loading reference model - {_packFileService.GetFullPath(file)}");
            var result = LoadModel(file, _settingsService.CurrentSettings.OnlyLoadLod0ForReferenceMeshes);
            if (result == null)
                return;

            EnsureSceneNodes();
            var referenceMeshNode = _sceneManager.GetNodeByName<GroupNode>(SpecialNodes.ReferenceMeshs);
            referenceMeshNode.AddObject(result);
        }

        SceneNode? LoadModel(PackFile file, bool onlyLoadRootNode)
        {
            var loadedNode = _complexMeshLoader.Load(file, _kitbasherRootScene.Player, onlyLoadRootNode, false);
            if (loadedNode == null)
            {
                _logger.Here().Error("Unable to load model");
                return null;
            }

            loadedNode.ForeachNodeRecursive((node) =>
            {
                node.IsEditable = false;
                if (node is ISelectable selectable)
                    selectable.IsSelectable = false;

                if (node is Rmv2MeshNode mesh && string.IsNullOrWhiteSpace(mesh.AttachmentPointName) == false)
                {
                    mesh.AnimationPlayer = _kitbasherRootScene.Player;
                    if (_kitbasherRootScene.Skeleton != null)
                    {
                        var boneIndex = _kitbasherRootScene.Skeleton.GetBoneIndexByName(mesh.AttachmentPointName);
                        mesh.AttachmentBoneResolver = new SkeletonBoneAnimationResolver(_kitbasherRootScene, boneIndex);
                    }
                }
            });

            return loadedNode;
        }
    }
}
