using Editors.GltfImportExport.Exporting.Exporters.RmvToGltf;
using Editors.GltfImportExport.Exporting.Exporters.RmvToGltf.Helpers;
using Editors.TextureImportExport.Exporting.Exporters.DdsToMaterialPng;
using Editors.TextureImportExport.Exporting.Exporters.DdsToNormalPng;
using GameWorld.Core.Services;
using Moq;
using Shared.Core.Events;
using Shared.GameFormats.RigidModel.Types;
using Shared.TestUtility;
using SharpGLTF.Schema2;
using Test.TestingUtility.TestUtility;

namespace Test.GltfImportExport.Exporting.Exporters.RmvToGlft
{

    public class RmvToGltfExporterTests
    {
        private readonly string _inputPackFileKarl = PathHelper.GetDataFolder("Data\\Karl_and_celestialgeneral_Pack");
        private readonly string _rmvFilePathKarl = @"variantmeshes\wh_variantmodels\hu1\emp\emp_karl_franz\emp_karl_franz.rigid_model_v2";
        private readonly string _wsModelFilePathKarl = @"variantmeshes\wh_variantmodels\hu1\emp\emp_karl_franz\emp_karl_franz.wsmodel";
        private readonly string _inputPackFileRome = PathHelper.GetDataFolder("Data\\Rome_Man_And_Shield_Pack");

        [Test]
        public void ExportsTrackedVariantMeshDefinitionAsOneComposedScene()
        {
            var pfs = PackFileServiceTestHelper.CreateFromFolder(_inputPackFileRome);
            var definition = pfs.FindFile(@"variantmeshes\_variantmodels\man\shield\celtic_oval_patterns.variantmeshdefinition");
            Assert.That(definition, Is.Not.Null);

            var normalExporter = new Mock<IDdsToNormalPngExporter>();
            var materialExporter = new Mock<IDdsToMaterialPngExporter>();
            var eventHub = new Mock<IGlobalEventHub>();
            using var skeletonLookup = new SkeletonAnimationLookUpHelper(pfs, eventHub.Object);
            var compositionResolver = new VariantMeshCompositionResolver(pfs, new ComplexMeshLoader(pfs));
            var sceneSaver = new TestGltfSceneSaver();
            var exporter = new RmvToGltfExporter(
                sceneSaver,
                new GltfMeshBuilder(),
                new GltfTextureHandler(normalExporter.Object, materialExporter.Object, pfs),
                new GltfSkeletonBuilder(pfs),
                new GltfAnimationBuilder(pfs),
                skeletonLookup,
                new ComplexMeshLoader(pfs),
                compositionResolver);

            exporter.Export(new RmvToGltfExporterSettings(
                definition!,
                [],
                Path.Combine(Path.GetTempPath(), "asset-editor-vmd.glb"),
                false,
                false,
                false,
                false,
                false));

            Assert.That(sceneSaver.IsSaveCalled, Is.True);
            Assert.That(sceneSaver.ModelRoot, Is.Not.Null);
            Assert.That(sceneSaver.ModelRoot!.LogicalMeshes, Is.Not.Empty);
            Assert.That(sceneSaver.ModelRoot.LogicalNodes.Any(x => x.Name.StartsWith("vmd_part_", StringComparison.Ordinal)), Is.True);
        }

        [Test]
        public void ExportsTrackedVariantMeshDefinitionToReloadableGlb()
        {
            var pfs = PackFileServiceTestHelper.CreateFromFolder(_inputPackFileRome);
            var definition = pfs.FindFile(@"variantmeshes\_variantmodels\man\shield\celtic_oval_patterns.variantmeshdefinition");
            Assert.That(definition, Is.Not.Null);

            var outputPath = Path.Combine(Path.GetTempPath(), $"asset-editor-vmd-{Guid.NewGuid():N}.glb");
            var normalExporter = new Mock<IDdsToNormalPngExporter>();
            var materialExporter = new Mock<IDdsToMaterialPngExporter>();
            var eventHub = new Mock<IGlobalEventHub>();
            using var skeletonLookup = new SkeletonAnimationLookUpHelper(pfs, eventHub.Object);
            var compositionResolver = new VariantMeshCompositionResolver(pfs, new ComplexMeshLoader(pfs));
            var exporter = new RmvToGltfExporter(
                new FileGltfSceneSaver(),
                new GltfMeshBuilder(),
                new GltfTextureHandler(normalExporter.Object, materialExporter.Object, pfs),
                new GltfSkeletonBuilder(pfs),
                new GltfAnimationBuilder(pfs),
                skeletonLookup,
                new ComplexMeshLoader(pfs),
                compositionResolver);

            try
            {
                exporter.Export(new RmvToGltfExporterSettings(
                    definition!,
                    [],
                    outputPath,
                    false,
                    false,
                    false,
                    false,
                    false));

                Assert.That(File.Exists(outputPath), Is.True);
                ModelRoot.Validate(outputPath);
                var reloaded = ModelRoot.Load(outputPath);
                Assert.That(reloaded.LogicalMeshes, Is.Not.Empty);
                Assert.That(reloaded.LogicalNodes.Any(x => x.Name.StartsWith("vmd_part_", StringComparison.Ordinal)), Is.True);
            }
            finally
            {
                if (File.Exists(outputPath))
                    File.Delete(outputPath);
            }
        }

        [Test]
        public void ExportsKarlRmvWithItsMaterialsMeshesAndSkeleton()
        {
            var pfs = PackFileServiceTestHelper.CreateFromFolder(_inputPackFileKarl);
            using var skeletonLookupHelper = new SkeletonAnimationLookUpHelper(pfs, new Mock<IGlobalEventHub>().Object);
            var textureHandler = new GltfTextureHandler(new Mock<IDdsToNormalPngExporter>().Object, new Mock<IDdsToMaterialPngExporter>().Object);
            var sceneSaver = new TestGltfSceneSaver();
            var exporter = new RmvToGltfExporter(
                sceneSaver,
                new GltfMeshBuilder(),
                textureHandler,
                new GltfSkeletonBuilder(pfs),
                new GltfAnimationBuilder(pfs),
                skeletonLookupHelper,
                new ComplexMeshLoader(pfs));
            var mesh = pfs.FindFile(_rmvFilePathKarl);

            // The scene saver only records the scene, so nothing is written to this path
            exporter.Export(new RmvToGltfExporterSettings(mesh!, [], Path.Combine(Path.GetTempPath(), "karl_export.glb"), true, true, true, true, true));

            Assert.That(sceneSaver.IsSaveCalled, Is.True);
            Assert.That(sceneSaver.FullSystemPath, Does.EndWith(".glb"));
            var model = sceneSaver.ModelRoot!;
            Assert.That(model, Is.Not.Null);
            Assert.Multiple(() =>
            {
                // Texture paths aren't checked: glTF validation wants the files on disk
                Assert.That(model.LogicalMaterials, Has.Count.EqualTo(4));
                Assert.That(model.LogicalMeshes, Has.Count.EqualTo(4));
                Assert.That(model.LogicalMeshes.Select(x => x.Primitives.Count), Is.All.GreaterThan(0), "a mesh with no primitives");
                Assert.That(model.LogicalSkins, Is.Not.Empty, "the skeleton was not exported");
                Assert.That(model.LogicalSkins.Select(x => x.JointsCount), Is.All.GreaterThan(1));
            });
        }

        [Test]
        public void ResolvesExplicitKarlWsModelWithAllLod0Parts()
        {
            var pfs = PackFileServiceTestHelper.CreateFromFolder(_inputPackFileKarl);
            var wsModel = pfs.FindFile(_wsModelFilePathKarl);
            Assert.That(wsModel, Is.Not.Null);

            var resolved = new ComplexMeshLoader(pfs).LoadModel(wsModel!);

            Assert.That(resolved.Metadata.InputFile, Is.SameAs(wsModel));
            Assert.That(resolved.Metadata.WsModel, Is.Not.Null);
            Assert.That(resolved.Metadata.GeometryFile?.Name, Does.EndWith("emp_karl_franz.rigid_model_v2"));
            Assert.That(resolved.FirstLod, Has.Count.EqualTo(4));
            Assert.That(resolved.FirstLod.All(x => x.Material.UsesWsModelMaterial), Is.True);
        }

        [Test]
        public void ResolvesNestedSiblingWsModelFromRmvInputPath()
        {
            var pfs = PackFileServiceTestHelper.CreateFromFolder(_inputPackFileKarl);
            var rmv = pfs.FindFile(_rmvFilePathKarl);
            Assert.That(rmv, Is.Not.Null);

            var resolved = new ComplexMeshLoader(pfs).LoadModel(rmv!);

            Assert.That(resolved.Metadata.WsModelFile, Is.Not.Null);
            Assert.That(pfs.GetFullPath(resolved.Metadata.WsModelFile!), Does.EndWith("emp_karl_franz.wsmodel"));
            Assert.That(resolved.FirstLod, Has.Count.EqualTo(4));
            Assert.That(resolved.FirstLod.All(x => x.Material.UsesWsModelMaterial), Is.True);
        }

        [Test]
        public void TextureExportUsesResolvedWsModelTexturePaths()
        {
            var pfs = PackFileServiceTestHelper.CreateFromFolder(_inputPackFileKarl);
            var wsModel = pfs.FindFile(_wsModelFilePathKarl)!;
            var asset = new ComplexMeshLoader(pfs).LoadModel(wsModel);
            var selectedTexture = asset.FirstLod[1].Material.GetTexture(TextureType.BaseColour);
            Assert.That(selectedTexture, Is.EqualTo("VariantMeshes/wh_variantmodels/hu1/emp/emp_karl_franz/tex/emp_karl_franz_body_01_base_colour.dds"));

            var materialPaths = new List<string>();
            var normalPaths = new List<string>();
            var normalExporter = new Mock<IDdsToNormalPngExporter>();
            normalExporter
                .Setup(x => x.Export(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Callback<string, string, bool>((path, _, _) => normalPaths.Add(path))
                .Returns((string)null!);
            var materialExporter = new Mock<IDdsToMaterialPngExporter>();
            materialExporter
                .Setup(x => x.Export(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Callback<string, string, bool>((path, _, _) => materialPaths.Add(path))
                .Returns((string)null!);

            var handler = new GltfTextureHandler(normalExporter.Object, materialExporter.Object, pfs);
            var settings = new RmvToGltfExporterSettings(
                wsModel,
                [],
                Path.Combine(Path.GetTempPath(), "asset-editor-ws-test.glb"),
                true,
                false,
                false,
                false,
                false);

            handler.HandleTextures(asset, settings);

            Assert.That(materialPaths, Does.Contain(selectedTexture));
            Assert.That(normalPaths, Does.Contain("VariantMeshes/wh_variantmodels/hu1/emp/emp_karl_franz/tex/emp_karl_franz_body_01_normal.dds"));
        }
    }

    internal sealed class FileGltfSceneSaver : IGltfSceneSaver
    {
        public void Save(ModelRoot modelRoot, string fullSystemPath)
            => modelRoot.Save(fullSystemPath);
    }
}
