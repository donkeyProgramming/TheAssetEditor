using System.Text;
using System.Text.RegularExpressions;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Utility;
using Shared.Core.ErrorHandling;
using Shared.GameFormats.RigidModel;

namespace Editors.KitbasherEditor.Services.SceneSaving.Lod.Strategies
{
    public abstract class LodGeneratorBase
    {
        // The bytes a rigid model has for a mesh name. Saving cuts off the rest.
        private const int MaxMeshNameBytes = 32;

        private readonly ILogger _logger;

        protected LodGeneratorBase(IScopedLogger scopedLogger)
        {
            _logger = scopedLogger.ForContext<LodGeneratorBase>();
        }

        protected abstract void ReduceMesh(Rmv2MeshNode rmv2MeshNode, float deductionRatio);

        // Reduces each mesh on its own unless a strategy reduces the model as a whole
        protected virtual void ReduceMeshes(List<Rmv2MeshNode> meshes, float deductionRatio)
        {
            foreach (var mesh in meshes)
                ReduceMesh(mesh, deductionRatio);
        }

        private void DeleteAllLods(List<Rmv2LodNode> lodRootNodes)
        {
            _logger.Here().Information($"Deleting all lods");

            foreach (var lod in lodRootNodes)
            {
                var itemsToDelete = new List<ISceneNode>();
                foreach (var child in lod.Children)
                    itemsToDelete.Add(child);

                foreach (var child in itemsToDelete)
                    child.Parent.RemoveObject(child);

                var numLods = lodRootNodes.Count;
                for (var i = 0; i < numLods; i++)
                    lodRootNodes[i].Parent.RemoveObject(lodRootNodes[i]);
            }

            _logger.Here().Information($"Completed Deleting all lods");
        }

        private void DeleteAllMeshes(Rmv2LodNode meshNode)
        {
            _logger.Here().Information($"Deleting all meshes for LOD {meshNode.LodValue} of node {meshNode.Name}");

            foreach (var lod in meshNode.GetAllModels(false))
            {
                var itemsToDelete = new List<ISceneNode>();
                foreach (var child in lod.Children)
                    itemsToDelete.Add(child);

                foreach (var child in itemsToDelete)
                    child.Parent.RemoveObject(child);
            }

            _logger.Here().Information($"Completed Deleting all meshes for LOD {meshNode.LodValue} of node {meshNode.Name}");
        }

        public void CreateLodsForRootNode(Rmv2ModelNode rootNode, List<LodGenerationSettings> lodGenerationSettings)
        {
            _logger.Here().Information($"Creating LODs for node {rootNode.Name} with {lodGenerationSettings.Count} LOD levels");

            var lods = rootNode.GetLodNodes();
            var generationSource = lods.First();
            var lodsToRemove = lods
                .Skip(1)
                .Take(rootNode.Children.Count - 1)
                .ToList();

            // Delete all the lods
            DeleteAllLods(lodsToRemove);

            foreach (var mesh in generationSource.GetAllModels(false))
                mesh.Name = GetLodMeshName(mesh.Name, 0);

            for (var i = 1; i < lodGenerationSettings.Count; i++)
            {
                var newLodNode = (Rmv2LodNode)generationSource.CreateCopyInstance();
                generationSource.CopyInto(newLodNode);
                newLodNode.LodValue = i;
                newLodNode.Name = "Lod " + newLodNode.LodValue;
                rootNode.AddObject(newLodNode);

                var meshList = generationSource.GetAllModelsGrouped(false).SelectMany(x => x.Value).ToList();
                var generatedLod = CreateLods(meshList, lodGenerationSettings[i], i);

                // Delete all models
                DeleteAllMeshes(newLodNode);

                // Add new meshes
                foreach (var mesh in generatedLod)
                    newLodNode.AddObject(mesh);
            }

            _logger.Here().Information($"Completed Creating LODs for node {rootNode.Name}");
        }

        List<Rmv2MeshNode> CreateLods(List<Rmv2MeshNode> originalModel, LodGenerationSettings settings, int lodIndex)
        {
            _logger.Here().Information($"Creating LOD {lodIndex} with settings: Deduction Ratio {settings.LodRectionFactor}, Optimize Alpha {settings.OptimizeAlpha}, Optimize Vertex {settings.OptimizeVertex}");

            var deductionRatio = settings.LodRectionFactor;
            var optimize = settings.OptimizeAlpha || settings.OptimizeVertex;

            // We want to work on a clone of all the meshes
            var originalMeshClone = originalModel.Select(x => SceneNodeHelper.CloneNode(x)).ToList();

            if (optimize)
            {
                foreach (var mesh in originalMeshClone)
                {
                    if (mesh.Geometry.VertexFormat != UiVertexFormat.Static)
                        mesh.Geometry.ChangeVertexType(UiVertexFormat.Weighted);

                    if (settings.OptimizeAlpha)
                        mesh.Material.GetCapability<IAlphaCapability>().UseAlpha = false;
                }

                // Combine if possible 
                var errorList = new ErrorList();
                var canCombine = ModelCombiner.HasPotentialCombineMeshes(originalMeshClone, out errorList);
                if (canCombine)
                {
                    var combinedMeshes= ModelCombiner.CombineMeshes(originalMeshClone, addPrefix: false);

                    foreach (var meshClones in originalMeshClone)
                        meshClones.Geometry.RemoveGraphicsCardResources();

                    originalMeshClone = combinedMeshes;
                }
            }

            // Reduce the polygon count
            foreach (var mesh in originalMeshClone)
                mesh.Name = GetLodMeshName(mesh.Name.Replace(" - Clone", ""), lodIndex);

            if (settings.LodRectionFactor != 1)
            {
                ReduceMeshes(originalMeshClone.Where(x => x.ReduceMeshOnLodGeneration).ToList(), deductionRatio);

                // Whole-model reduction can remove every part of a mesh (all of a fur card set, say)
                var emptyMeshes = originalMeshClone.Where(x => x.Geometry.IndexArray.Length == 0).ToList();
                foreach (var mesh in emptyMeshes)
                {
                    _logger.Here().Information($"LOD {lodIndex}: mesh {mesh.Name} was reduced away entirely");
                    mesh.Geometry.RemoveGraphicsCardResources();
                    originalMeshClone.Remove(mesh);
                }
            }

            _logger.Here().Information($"Completed Creating LOD {lodIndex} with settings: Deduction Ratio {settings.LodRectionFactor}, Optimize Alpha {settings.OptimizeAlpha}, Optimize Vertex {settings.OptimizeVertex}");

            return originalMeshClone;
        }

        private static string GetLodMeshName(string name, int lodIndex)
        {
            var baseName = Regex.Replace(name, @"_lod[0-9]+$", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var suffix = $"_lod{lodIndex + 1}";

            // Shorten the name, not the suffix, when both don't fit
            while (Encoding.UTF8.GetByteCount(baseName) + suffix.Length > MaxMeshNameBytes)
                baseName = baseName[..^1];

            return baseName + suffix;
        }
    }
}
