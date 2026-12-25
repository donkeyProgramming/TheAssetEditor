using GameWorld.Core.Animation;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Vertex;
using Shared.GameFormats.RigidModel.Vertex.Formats;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace GameWorld.Core.Test.Services
{
    internal class ComplexMeshLoaderTests
    {
        const string IonHead = "ION_head.rigid_model_v2";

        static RmvFile LoadIonHead()
        {
            var path = PathHelper.GetDataFile(Path.Combine("Ion_Pack", IonHead));
            return ModelFactory.Create().Load(File.ReadAllBytes(path));
        }

        static ComplexMesh CreateMetadata(RmvFile model)
        {
            using var runner = new AssetEditorTestRunner([], Game.FruitOfTheDragon);
            using var scope = runner.ServiceProvider.CreateScope();
            return scope.ServiceProvider.GetRequiredService<ComplexMeshLoader>().LoadModel(model, IonHead);
        }

        static int CountMeshes(ComplexMesh metadata) => metadata.Lods.Sum(lod => lod.Count);

                [Test]
                public void VariantPreview_DirectPartsAndSceneUseTheSameFirstLod()
                {
                        using var runner = new AssetEditorTestRunner([], Game.FruitOfTheDragon);
                        using var scope = runner.ServiceProvider.CreateScope();
                        var pack = runner.CreateOutputPack();
                        var bytes = File.ReadAllBytes(PathHelper.GetDataFile(Path.Combine("Ion_Pack", IonHead)));
                        runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("models", PackFile.CreateFromBytes(IonHead, bytes))]);
                        var file = PackFile.CreateFromBytes("preview.variantmeshdefinition", """
                                <VARIANT_MESH><SLOT name="head" attach_point="neck">
                                    <VARIANT_MESH model="missing.rigid_model_v2"/>
                                    <VARIANT_MESH model="models\ion_head.rigid_model_v2"/>
                                    <VARIANT_MESH model="models\ion_head.rigid_model_v2"/>
                                </SLOT></VARIANT_MESH>
                                """u8.ToArray());
                        var loader = scope.ServiceProvider.GetRequiredService<ComplexMeshLoader>();
                        var preview = loader.Load(file, onlyLoadFirstMesh: true);
                        var direct = scope.ServiceProvider.GetRequiredService<MeshPartBuilder>().Build(preview.FirstLodParts());
                        var player = new AnimationPlayer();
                        var scene = scope.ServiceProvider.GetRequiredService<SceneNodeBuilder>().CreateFromComplexMesh(preview, player, onlyLoadRootNode: true);
                        var nodes = SceneNodeHelper.GetChildrenOfType<Rmv2MeshNode>(scene);
                        Assert.That(direct, Is.Not.Empty);
                        Assert.That(loader.Load(file).FirstLodParts().Count(), Is.EqualTo(direct.Count * 2));
                        Assert.That(nodes.Select(x => x.Name), Is.EqualTo(direct.Select(x => x.Name)));
                        Assert.That(nodes.All(x => x.AnimationPlayer == player && x.AttachmentPointName == "neck"), Is.True);
                        Assert.That(nodes[0].Geometry, Is.Not.SameAs(direct[0].Geometry));
                        Assert.That(preview.GetSkeletonName(), Is.EqualTo(SceneNodeHelper.GetSkeletonName(scene)));
                        foreach (var part in direct) part.Geometry.Dispose();
                        foreach (var node in nodes) node.Geometry.Dispose();
                }
        static int CountRenderableMeshes(ComplexMesh metadata) => metadata.Lods.Sum(lod => lod.Count(mesh => mesh.IsRenderable));

        // The V9 static LODs carry a vertex layout; they are shown, not skipped
        [Test]
        public void MeshesWithAVertexLayoutAndAToolFormat_AreLoaded()
        {
            var model = LoadIonHead();
            var expected = model.ModelList.Sum(lod => lod.Length);
            Assume.That(model.ModelList.SelectMany(x => x).Any(x => x.Mesh.VertexLayout != null), "the model has a vertex layout");

            var metadata = CreateMetadata(model);

            Assert.That(CountMeshes(metadata), Is.EqualTo(expected));
            Assert.That(metadata.SkeletonName, Is.EqualTo(model.Header.SkeletonName));
        }

        // Sway, Rome 2's trees and water have no tool vertex format, so they remain in metadata but are not rendered.
        [TestCase(VertexFormat.Sway)]
        [TestCase(VertexFormat.Rome2Tree)]
        [TestCase(VertexFormat.Rome2Water)]
        public void MeshesWithoutAToolFormat_AreSkipped_AndDoNotFailTheModel(VertexFormat format)
        {
            var model = LoadIonHead();
            var expected = model.ModelList.Sum(lod => lod.Length);
            ((WeightedMaterial)model.ModelList[4][0].Material).BinaryVertexFormat = format;

            var metadata = CreateMetadata(model);

            Assert.That(CountMeshes(metadata), Is.EqualTo(expected));
            Assert.That(CountRenderableMeshes(metadata), Is.EqualTo(expected - 1));
        }

        // Trees and grass have a tool vertex format, but showing them as ordinary static meshes drops their wind data on save
        [Test]
        public void TreeMesh_IsSkipped()
        {
            var model = LoadIonHead();
            var expected = model.ModelList.Sum(lod => lod.Length);
            ((WeightedMaterial)model.ModelList[4][0].Material).BinaryVertexFormat = VertexFormat.CustomTerrain;
            model.ModelList[4][0].Mesh.VertexLayout = new VegetationVertexLayout();

            var metadata = CreateMetadata(model);

            Assert.That(CountMeshes(metadata), Is.EqualTo(expected));
            Assert.That(CountRenderableMeshes(metadata), Is.EqualTo(expected - 1));
        }

        [Test]
        public void GrassMesh_IsSkipped()
        {
            var model = LoadIonHead();
            var expected = model.ModelList.Sum(lod => lod.Length);
            ((WeightedMaterial)model.ModelList[4][0].Material).BinaryVertexFormat = VertexFormat.Position16_bit;
            model.ModelList[4][0].Mesh.VertexLayout = new GrassVertexLayout();

            var metadata = CreateMetadata(model);

            Assert.That(CountMeshes(metadata), Is.EqualTo(expected));
            Assert.That(CountRenderableMeshes(metadata), Is.EqualTo(expected - 1));
        }
    }
}
