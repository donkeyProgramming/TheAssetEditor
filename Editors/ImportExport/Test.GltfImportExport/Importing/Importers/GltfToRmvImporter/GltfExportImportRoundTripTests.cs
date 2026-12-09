using System.Numerics;
using Editors.GltfImportExport.Exporting.Exporters.RmvToGltf;
using Editors.GltfImportExport.Exporting.Exporters.RmvToGltf.Helpers;
using Editors.GltfImportExport.Importing.Importers.GltfToRmv;
using Editors.GltfImportExport.Importing.Importers.GltfToRmv.Helper;
using Editors.TextureImportExport.Exporting.Exporters.DdsToMaterialPng;
using Editors.TextureImportExport.Exporting.Exporters.DdsToNormalPng;
using GameWorld.Core.Services;
using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models.Containers;
using Shared.GameFormats.Animation;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.Transforms;
using Shared.TestUtility;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Schema2;
using Test.GltfImportExport.Exporting.Exporters.RmvToGlft;
using Test.TestingUtility.TestUtility;

namespace Test.GltfImportExport.Importing.Importers.GltfImporterTest;

// Issue #247: a glTF the advanced export just wrote must import back
public class GltfExportImportRoundTripTests
{
    private readonly string _inputPackFileKarl = PathHelper.GetDataFolder("Data\\Karl_and_celestialgeneral_Pack");
    private const string KarlRmvPath = @"variantmeshes\wh_variantmodels\hu1\emp\emp_karl_franz\emp_karl_franz.rigid_model_v2";

    [Test]
    public void ExportedKarl_ImportsBackWithEveryMeshWeighted()
    {
        var pfs = PackFileServiceTestHelper.CreateFromFolder(_inputPackFileKarl);
        using var skeletonLookup = new SkeletonAnimationLookUpHelper(pfs, new Mock<IGlobalEventHub>().Object);
        var exporter = new RmvToGltfExporter(
            new FileGltfSceneSaver(),
            new GltfMeshBuilder(),
            new GltfTextureHandler(new Mock<IDdsToNormalPngExporter>().Object, new Mock<IDdsToMaterialPngExporter>().Object),
            new GltfSkeletonBuilder(pfs),
            new GltfAnimationBuilder(pfs),
            skeletonLookup,
            new ModelAssetResolver(pfs));

        var folder = Path.Combine(Path.GetTempPath(), $"ae-roundtrip-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var glbPath = Path.Combine(folder, "karl_roundtrip.glb");
        try
        {
            // The skeleton goes into the glTF only with "Export animations" ticked
            exporter.Export(new RmvToGltfExporterSettings(pfs.FindFile(KarlRmvPath)!, [], glbPath, false, false, false, true, false));
            Assert.That(File.Exists(glbPath), Is.True);

            var destination = PackFileServiceTestHelper.CreatePackFile("roundtrip");
            var importer = new GltfImporter(pfs, skeletonLookup, new RmvMaterialBuilder());
            var result = importer.Import(Settings(glbPath, destination));

            Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Errors));
            var rmv = ReadImportedRmv(destination);
            var models = rmv.ModelList[0];
            Assert.Multiple(() =>
            {
                Assert.That(models, Has.Length.EqualTo(4));
                Assert.That(rmv.Header.SkeletonName, Is.EqualTo("humanoid01"));
                foreach (var model in models)
                    AssertWeightsSumToOne(model);
            });
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    // The exporter writes a mesh without weights unskinned even when the model has a skeleton;
    // importing it back must keep the skinned mesh weighted and the other one static
    [Test]
    public void SkinnedAndUnskinnedMeshesUnderOneSkeleton_ImportsBoth()
    {
        var modelRoot = ModelRoot.CreateModel();
        var scene = modelRoot.UseScene("default");
        scene.CreateNode("//skeleton//test_skeleton");
        var root = scene.CreateNode("root");
        var child = root.CreateNode("child");

        var skinned = new MeshBuilder<VertexPositionNormalTangent, VertexTexture1, VertexJoints4>("skinned");
        AddTriangle(skinned.UsePrimitive(new MaterialBuilder("skinned_material").WithMetallicRoughness()));
        scene.CreateNode("skinned_node").WithSkinnedMesh(modelRoot.CreateMesh(skinned), (root, Matrix4x4.Identity), (child, Matrix4x4.Identity));

        var rigid = new MeshBuilder<VertexPositionNormalTangent, VertexTexture1, VertexEmpty>("rigid");
        var rigidPrimitive = rigid.UsePrimitive(new MaterialBuilder("rigid_material").WithMetallicRoughness());
        rigidPrimitive.AddTriangle(RigidVertex(0, 0), RigidVertex(1, 0), RigidVertex(0, 1));
        scene.CreateNode("rigid_node").WithMesh(modelRoot.CreateMesh(rigid));

        var glbPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.glb");
        try
        {
            modelRoot.SaveGLB(glbPath);
            var skeletonLookup = new Mock<ISkeletonAnimationLookUpHelper>();
            skeletonLookup.Setup(x => x.GetSkeletonFileFromName("test_skeleton")).Returns(CreateSkeletonFile("test_skeleton"));
            var importer = new GltfImporter(PackFileServiceTestHelper.CreateFromFolder(TestData.InputPack), skeletonLookup.Object, new RmvMaterialBuilder());
            var destination = PackFileServiceTestHelper.CreatePackFile("test");

            var result = importer.Import(Settings(glbPath, destination));

            Assert.That(result.Succeeded, Is.True, string.Join(Environment.NewLine, result.Errors));
            var models = ReadImportedRmv(destination).ModelList[0];
            Assert.That(models.Select(x => x.Material.ModelName), Is.EquivalentTo(new[] { "skinned_node", "rigid_node" }));
            var skinnedModel = models.Single(x => x.Material.ModelName == "skinned_node");
            var rigidModel = models.Single(x => x.Material.ModelName == "rigid_node");
            Assert.Multiple(() =>
            {
                Assert.That(skinnedModel.Material.MaterialId, Is.EqualTo(ModelMaterialEnum.weighted));
                AssertWeightsSumToOne(skinnedModel);
                Assert.That(rigidModel.Material.MaterialId, Is.EqualTo(ModelMaterialEnum.default_type));
                Assert.That(rigidModel.Mesh.VertexList.Select(v => v.WeightCount), Is.All.EqualTo(0));
            });
        }
        finally
        {
            File.Delete(glbPath);
        }
    }

    static GltfImporterSettings Settings(string glbPath, PackFileContainer destination) =>
        new(glbPath, "models", destination, destination.PackFileSettings.GameVersion, true, false, false, false, false, 20);

    static RmvFile ReadImportedRmv(PackFileContainer destination)
    {
        var file = destination.FileList.Single(x => x.Key.EndsWith(".rigid_model_v2", StringComparison.Ordinal)).Value;
        return ModelFactory.Create().Load(file.DataSource.ReadData());
    }

    static void AssertWeightsSumToOne(RmvModel model)
    {
        var vertices = model.Mesh.VertexList;
        Assert.That(vertices.Count(v => v.WeightCount == 0), Is.Zero, $"unweighted vertices in {model.Material.ModelName}");
        Assert.That(vertices.Count(v => Math.Abs(v.BoneWeight.Sum() - 1) > 0.05f), Is.Zero, $"vertices in {model.Material.ModelName} whose weights don't sum to 1");
    }

    static void AddTriangle(IPrimitiveBuilder primitive) =>
        primitive.AddTriangle(GltfTestHelpers.CreateVertex(0, 0), GltfTestHelpers.CreateVertex(1, 0), GltfTestHelpers.CreateVertex(0, 1));

    static VertexBuilder<VertexPositionNormalTangent, VertexTexture1, VertexEmpty> RigidVertex(float x, float y)
    {
        var vertex = new VertexBuilder<VertexPositionNormalTangent, VertexTexture1, VertexEmpty>();
        vertex.Geometry.Position = new Vector3(x + 2, y, 0);
        vertex.Geometry.Normal = Vector3.UnitZ;
        vertex.Geometry.Tangent = new Vector4(1, 0, 0, 1);
        vertex.Material.TexCoord = new Vector2(x, y);
        return vertex;
    }

    static AnimationFile CreateSkeletonFile(string skeletonName)
    {
        var frame = new AnimationFile.Frame
        {
            Transforms = [new RmvVector3(0, 0, 0), new RmvVector3(0, 1, 0)],
            Quaternion = [new RmvVector4(0, 0, 0, 1), new RmvVector4(0, 0, 0, 1)],
        };
        return new AnimationFile
        {
            Header = new AnimationFile.AnimationHeader { Version = 7, SkeletonName = skeletonName, AnimationTotalPlayTimeInSec = 0.1f },
            Bones =
            [
                new AnimationFile.BoneInfo { Id = 0, ParentId = -1, Name = "root" },
                new AnimationFile.BoneInfo { Id = 1, ParentId = 0, Name = "child" },
            ],
            AnimationParts = [new AnimationFile.AnimationPart { DynamicFrames = [frame, frame] }],
        };
    }
}
