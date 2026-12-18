using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Games;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Vertex;
using Shared.GameFormats.RigidModel.Vertex.Formats;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace GameWorld.Core.Test.Services
{
    internal class Rmv2ModelNodeLoaderTests
    {
        const string IonHead = "ION_head.rigid_model_v2";

        static RmvFile LoadIonHead()
        {
            var path = PathHelper.GetDataFile(Path.Combine("Ion_Pack", IonHead));
            return ModelFactory.Create().Load(File.ReadAllBytes(path));
        }

        static List<Rmv2MeshNode> CreateMeshNodes(RmvFile model)
        {
            using var runner = new AssetEditorTestRunner([], Game.FruitOfTheDragon);
            using var scope = runner.ServiceProvider.CreateScope();
            return scope.ServiceProvider.GetRequiredService<Rmv2ModelNodeLoader>()
                .CreateModelNodesFromFile(model, IonHead, false)
                .SelectMany(x => x.Children.OfType<Rmv2MeshNode>())
                .ToList();
        }

        // The V9 static LODs carry a vertex layout; they are shown, not skipped
        [Test]
        public void MeshesWithAVertexLayoutAndAToolFormat_AreLoaded()
        {
            var model = LoadIonHead();
            var expected = model.ModelList.Sum(lod => lod.Length);
            Assume.That(model.ModelList.SelectMany(x => x).Any(x => x.Mesh.VertexLayout != null), "the model has a vertex layout");

            var meshes = CreateMeshNodes(model);

            Assert.That(meshes, Has.Count.EqualTo(expected));
        }

        // Sway, Rome 2's trees and water have no tool vertex format, so the mesh is skipped instead of failing the whole model
        [TestCase(VertexFormat.Sway)]
        [TestCase(VertexFormat.Rome2Tree)]
        [TestCase(VertexFormat.Rome2Water)]
        public void MeshesWithoutAToolFormat_AreSkipped_AndDoNotFailTheModel(VertexFormat format)
        {
            var model = LoadIonHead();
            var expected = model.ModelList.Sum(lod => lod.Length);
            ((WeightedMaterial)model.ModelList[4][0].Material).BinaryVertexFormat = format;

            var meshes = CreateMeshNodes(model);

            Assert.That(meshes, Has.Count.EqualTo(expected - 1));
        }

        // Trees and grass have a tool vertex format, but showing them as ordinary static meshes drops their wind data on save
        [Test]
        public void TreeMesh_IsSkipped()
        {
            var model = LoadIonHead();
            var expected = model.ModelList.Sum(lod => lod.Length);
            ((WeightedMaterial)model.ModelList[4][0].Material).BinaryVertexFormat = VertexFormat.CustomTerrain;
            model.ModelList[4][0].Mesh.VertexLayout = new VegetationVertexLayout();

            var meshes = CreateMeshNodes(model);

            Assert.That(meshes, Has.Count.EqualTo(expected - 1));
        }

        [Test]
        public void GrassMesh_IsSkipped()
        {
            var model = LoadIonHead();
            var expected = model.ModelList.Sum(lod => lod.Length);
            ((WeightedMaterial)model.ModelList[4][0].Material).BinaryVertexFormat = VertexFormat.Position16_bit;
            model.ModelList[4][0].Mesh.VertexLayout = new GrassVertexLayout();

            var meshes = CreateMeshNodes(model);

            Assert.That(meshes, Has.Count.EqualTo(expected - 1));
        }
    }
}
