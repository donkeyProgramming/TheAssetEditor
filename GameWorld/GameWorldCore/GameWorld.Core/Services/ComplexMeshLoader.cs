using System.IO;
using GameWorld.Core.Animation;
using GameWorld.Core.SceneNodes;
using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.Vmd;
using static Shared.GameFormats.Vmd.VariantMeshDefinition;

namespace GameWorld.Core.Services
{
    public class ComplexMeshLoader
    {
        private readonly ILogger _logger;
        private readonly IPackFileService _packFileService;
        private readonly Rmv2ModelNodeLoader _rmv2ModelNodeLoader;
        private readonly IModelAssetResolver _modelAssetResolver;
        private readonly IVariantMeshCompositionResolver _variantMeshCompositionResolver;

        public ComplexMeshLoader(
            Rmv2ModelNodeLoader rmv2ModelNodeLoader,
            IPackFileService packFileService,
            IScopedLogger scopedLogger,
            IModelAssetResolver? modelAssetResolver = null,
            IVariantMeshCompositionResolver? variantMeshCompositionResolver = null)
        {
            _logger = scopedLogger.ForContext<ComplexMeshLoader>();
            _packFileService = packFileService;
            _rmv2ModelNodeLoader = rmv2ModelNodeLoader;
            _modelAssetResolver = modelAssetResolver ?? new ModelAssetResolver(packFileService);
            _variantMeshCompositionResolver = variantMeshCompositionResolver ?? new VariantMeshCompositionResolver(packFileService, _modelAssetResolver);
        }

        public SceneNode Load(PackFile file, SceneNode? parent, AnimationPlayer player, bool onlyLoadRootNode, bool onlyLoadFirstMesh)
        {
            return Load(file, parent, player, null, onlyLoadRootNode, onlyLoadFirstMesh);
        }

        public SceneNode Load(PackFile file, AnimationPlayer player, bool onlyLoadRootNode, bool onlyLoadFirstMesh)
        {
            return Load(file, null, player, null, onlyLoadRootNode, onlyLoadFirstMesh);
        }

        SceneNode Load(PackFile file, SceneNode? parent, AnimationPlayer player, string? attachmentPointName, bool onlyLoadRootNode, bool onlyLoadFirstMesh)
        {
            try
            {
                if (file == null)
                    throw new Exception("File is null in SceneLoader::Load");

                _logger.Here().Information($"Attempting to load file {file.Name}");

                switch (file.Extension)
                {
                    case ".variantmeshdefinition":
                        LoadVariantMesh(file, ref parent, player, attachmentPointName, onlyLoadRootNode, onlyLoadFirstMesh);
                        break;

                    case ".rigid_model_v2":
                        LoadRigidMesh(file, ref parent, player, attachmentPointName, onlyLoadRootNode);
                        break;

                    case ".wsmodel":
                        LoadWsModel(file, ref parent, player, attachmentPointName, onlyLoadRootNode);
                        break;
                    default:
                        throw new Exception("Unknown mesh extention");
                }

                return parent!;
            }
            catch (Exception e)
            {
                var packFileOwner = _packFileService.GetPackFileContainer(file);
                var errorMessage = $"Failed to load file : '{file.Name}' from '{packFileOwner?.Name}' - IsCa:{packFileOwner?.IsCaPackFile}";
                _logger.Here().Error(errorMessage);
                _logger.Here().Error("Error : " + e.ToString());

                throw new Exception(errorMessage, e);
            }
        }

        void Load(string path, SceneNode parent, AnimationPlayer player, string? attachmentPointName, bool onlyLoadRootNode, bool onlyLoadFirstMesh)
        {
            var file = _packFileService.FindFile(path);
            if (file == null)
            {
                _logger.Here().Error($"File {path} not found");
                return;
            }

            Load(file, parent, player, attachmentPointName, onlyLoadRootNode, onlyLoadFirstMesh);
        }


        void LoadVariantMesh(PackFile file, ref SceneNode? parent, AnimationPlayer player, string? attachmentPointName, bool onlyLoadRootNode, bool onlyLoadFirstMesh)
        {
            var composition = _variantMeshCompositionResolver.Resolve(file);
            if (composition.ResolutionDiagnostics.IsEmpty)
            {
                foreach (var diagnostic in composition.Diagnostics)
                    _logger.Here().Warning(diagnostic);
            }
            else
            {
                foreach (var diagnostic in composition.ResolutionDiagnostics)
                    _logger.Here().Warning("{Code}: {Message}", diagnostic.Code, diagnostic.Message);
            }

            var variantMeshElement = new VariantMeshNode(file.Name);
            if (parent == null)
                parent = variantMeshElement;
            else
                parent.AddObject(variantMeshElement);

            if (!composition.HasRenderableContent || composition.Root == null)
                return;

            LoadResolvedVariantNode(composition.Root, variantMeshElement, player, attachmentPointName, onlyLoadRootNode, onlyLoadFirstMesh);
        }

        void LoadResolvedVariantNode(
            ResolvedVariantMeshNode node,
            SceneNode root,
            AnimationPlayer player,
            string? attachmentPointName,
            bool onlyLoadRootNode,
            bool onlyLoadFirstMesh)
        {
            if (node.ResolvedModelReference != null)
                LoadResolvedVariantNode(node.ResolvedModelReference, root, player, attachmentPointName, onlyLoadRootNode, onlyLoadFirstMesh);

            if (node.ModelAsset != null)
            {
                SceneNode? modelParent = root;
                LoadRigidMesh(node.ModelAsset, ref modelParent, player, attachmentPointName, onlyLoadRootNode);
            }

            foreach (var slot in node.Slots)
            {
                if (slot.SelectedChild == null)
                    continue;

                var slotNode = root.AddObject(new SlotNode(slot.Name + " " + slot.AttachmentPoint, slot.AttachmentPoint));
                LoadResolvedVariantNode(slot.SelectedChild, slotNode, player, slot.AttachmentPoint, onlyLoadRootNode, onlyLoadFirstMesh);
            }
        }

        Rmv2ModelNode LoadRigidMesh(PackFile file, ref SceneNode? parent, AnimationPlayer player, string? attachmentPointName, bool onlyLoadRootNode)
        {
            var asset = _modelAssetResolver.Resolve(file);
            return LoadRigidMesh(asset, ref parent, player, attachmentPointName, onlyLoadRootNode);
        }

        Rmv2ModelNode LoadRigidMesh(ResolvedModelAsset asset, ref SceneNode? parent, AnimationPlayer player, string? attachmentPointName, bool onlyLoadRootNode)
        {
            var modelFullPath = _packFileService.GetFullPath(asset.GeometryFile);
            var modelNode = new Rmv2ModelNode(Path.GetFileName(asset.GeometryFile.Name));
            var lodNodes = _rmv2ModelNodeLoader.CreateModelNodesFromAsset(asset, modelFullPath, onlyLoadRootNode);
            foreach (var lodNode in lodNodes)
            {
                SceneNodeHelper
                    .GetChildrenOfType<Rmv2MeshNode>(lodNode)
                    .ForEach(x => x.AnimationPlayer = player);

                modelNode.AddObject(lodNode);
            }


            foreach (var mesh in modelNode.GetMeshNodes(0))
                mesh.AttachmentPointName = attachmentPointName ?? string.Empty;

            if (parent == null)
                parent = modelNode;
            else
                parent.AddObject(modelNode);

            return modelNode;
        }

        void LoadWsModel(PackFile file, ref SceneNode? parent, AnimationPlayer player, string? attachmentPointName, bool onlyLoadRootNode)
        {
            var wsModelNode = new WsModelGroup("WsModel - " + file.Name);
            if (parent == null)
                parent = wsModelNode;
            else
                parent.AddObject(wsModelNode);

            var modelAsBase = wsModelNode as SceneNode;
            _ = LoadRigidMesh(_modelAssetResolver.Resolve(file), ref modelAsBase, player, attachmentPointName, onlyLoadRootNode);
        }
    }
}
