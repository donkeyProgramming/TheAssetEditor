using System.IO;
using Editors.KitbasherEditor.Services;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Vertex.Formats;
using Test.TestingUtility.TestUtility;

namespace Test.KitbashEditor.Services
{
    // The warning has to name every mesh the scene leaves out, or a save drops them without a word
    public class LostMeshesMessageTests
    {
        const int LodIndex = 4;

        static RmvFile LoadIonHead()
        {
            var path = PathHelper.GetDataFile(Path.Combine("Ion_Pack", "ION_head.rigid_model_v2"));
            return ModelFactory.Create().Load(File.ReadAllBytes(path));
        }

        static WeightedMaterial FirstMaterialOfLod(RmvFile model) => (WeightedMaterial)model.ModelList[LodIndex][0].Material;

        static string? Message(RmvFile model) => KitbashSceneCreator.BuildLostMeshesMessage(model, [], "ION_head.rigid_model_v2");

        static void AssertReported(string? message)
        {
            Assert.That(message, Is.Not.Null, "the mesh is left out of the scene without a warning");
            Assert.That(message, Does.Contain($"{LodIndex}/0"));
        }

        [Test]
        public void ModelTheSceneShowsInFull_HasNoMessage()
        {
            var model = LoadIonHead();
            foreach (var mesh in model.ModelList.SelectMany(x => x))
                mesh.Mesh.VertexLayout = null;

            Assert.That(Message(model), Is.Null);
        }

        // The V9 static LODs are shown, but a save writes them as ordinary meshes
        [Test]
        public void ShownMeshWithAVertexLayout_IsReportedAsChangedOnSave()
        {
            var model = LoadIonHead();
            Assume.That(model.ModelList.SelectMany(x => x).Any(x => x.Mesh.VertexLayout != null), "the model has a vertex layout");

            var message = Message(model);

            Assert.That(message, Does.Contain("special vertex layout"));
            Assert.That(message, Does.Not.Contain("will be missing"));
        }

        // The scene has no vertex type for these, so the mesh is skipped
        [TestCase(VertexFormat.Sway)]
        [TestCase(VertexFormat.Rome2Tree)]
        [TestCase(VertexFormat.Rome2Water)]
        public void MeshWithoutAToolVertexFormat_IsReported(VertexFormat format)
        {
            var model = LoadIonHead();
            FirstMaterialOfLod(model).BinaryVertexFormat = format;

            var message = Message(model);

            AssertReported(message);
        }

        // Trees and grass have a vertex type, but their wind data is lost when they are saved as ordinary static meshes
        [Test]
        public void TreeMesh_IsReported()
        {
            var model = LoadIonHead();
            FirstMaterialOfLod(model).BinaryVertexFormat = VertexFormat.CustomTerrain;
            model.ModelList[LodIndex][0].Mesh.VertexLayout = new VegetationVertexLayout();

            AssertReported(Message(model));
        }

        [Test]
        public void GrassMesh_IsReported()
        {
            var model = LoadIonHead();
            FirstMaterialOfLod(model).BinaryVertexFormat = VertexFormat.Position16_bit;
            model.ModelList[LodIndex][0].Mesh.VertexLayout = new GrassVertexLayout();

            AssertReported(Message(model));
        }
    }
}
