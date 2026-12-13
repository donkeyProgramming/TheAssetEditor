using Shared.Core.Services;

using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.Rendering.Materials;
using GameWorld.Core.Services;
using Moq;
using Shared.Core.ErrorHandling;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.LodHeader;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.TestUtility;
using Test.TestingUtility.TestUtility;

namespace GameWorld.Core.Test.Services;

public class VariantMeshCompositionResolverTests
{
    private readonly string _romePack = PathHelper.GetDataFolder("Data\\Rome_Man_And_Shield_Pack");

    [Test]
    public void SelectsFirstCandidateThatLoadsSuccessfully()
    {
        var first = PackFile.CreateFromASCII("first.rigid_model_v2", "first");
        var second = PackFile.CreateFromASCII("second.rigid_model_v2", "second");
        var root = PackFile.CreateFromASCII("root.variantmeshdefinition", """
            <VARIANT_MESH>
              <SLOT name="weapon" attach_point="hand">
                <VARIANT_MESH_REFERENCE definition="first.rigid_model_v2" />
                <VARIANT_MESH_REFERENCE definition="second.rigid_model_v2" />
              </SLOT>
            </VARIANT_MESH>
            """);

        var files = new[] { root, first, second };
        var packFileService = CreatePackFileService(files);
        var modelResolver = new Mock<IModelAssetResolver>(MockBehavior.Strict);
        modelResolver
            .Setup(x => x.Resolve(first))
            .Throws(new ModelAssetResolutionException("broken first candidate"));
        modelResolver
            .Setup(x => x.Resolve(second))
            .Returns(CreatePlaceholderAsset(second));

        var result = new VariantMeshCompositionResolver(packFileService.Object, modelResolver.Object).Resolve(root);

        Assert.That(result.HasRenderableContent, Is.True);
        Assert.That(result.Root!.Slots, Has.Count.EqualTo(1));
        Assert.That(result.Root.Slots[0].AttachmentPoint, Is.EqualTo("hand"));
        Assert.That(result.Root.Slots[0].SelectedChild!.ModelAsset!.InputFile, Is.SameAs(second));
        Assert.That(result.Diagnostics.Any(x => x.Contains("broken first candidate", StringComparison.Ordinal)), Is.True);
        Assert.That(result.CandidateOutcomes, Has.Some.Matches<VariantMeshCandidateOutcome>(x
            => x.Kind == VariantMeshCandidateKind.ExternalReference
               && x.Reference == "second.rigid_model_v2"
               && x.Reason == VariantMeshCandidateSelectionReason.Selected
               && x.IsSelected));
    }

    [Test]
    public void DetectsNestedCaseInsensitiveCycleWithDiagnostic()
    {
        var root = PackFile.CreateFromASCII("Models\\Root.variantmeshdefinition", """
            <VARIANT_MESH>
              <SLOT name="child">
                <VARIANT_MESH_REFERENCE definition="models/Child.variantmeshdefinition" />
              </SLOT>
            </VARIANT_MESH>
            """);
        var child = PackFile.CreateFromASCII("Models\\Child.variantmeshdefinition", """
            <VARIANT_MESH>
              <SLOT name="back">
                <VARIANT_MESH_REFERENCE definition="models/root.VARIANTMESHDEFINITION" />
              </SLOT>
            </VARIANT_MESH>
            """);

        var packFileService = CreatePackFileService(root, child);
        var result = new VariantMeshCompositionResolver(packFileService.Object, new Mock<IModelAssetResolver>().Object).Resolve(root);

        Assert.That(result.HasRenderableContent, Is.False);
        Assert.That(result.Diagnostics.Any(x => x.Contains("cycle", StringComparison.OrdinalIgnoreCase)), Is.True);
        Assert.That(result.Diagnostics.Any(x => x.Contains("root.variantmeshdefinition", StringComparison.OrdinalIgnoreCase)), Is.True);
        Assert.That(result.ResolutionState, Is.EqualTo(ResolutionState.Failed));
        Assert.That(result.ResolutionDiagnostics.Any(x => x.Code == ResolutionDiagnosticCode.VariantMeshDefinitionCycle), Is.True);
    }

    [Test]
    public void ResolvesNestedVmdModelReference()
    {
        var root = PackFile.CreateFromASCII("Models\\Root.variantmeshdefinition", """
            <VARIANT_MESH>
              <SLOT name="child" attach_point="hand">
                <VARIANT_MESH_REFERENCE definition="models/Child.variantmeshdefinition" />
              </SLOT>
            </VARIANT_MESH>
            """);
        var child = PackFile.CreateFromASCII("Models\\Child.variantmeshdefinition", """
            <VARIANT_MESH model="models/Body.rigid_model_v2" />
            """);
        var model = PackFile.CreateFromASCII("Models\\Body.rigid_model_v2", "body");
        var packFileService = CreatePackFileService(root, child, model);
        var modelResolver = new Mock<IModelAssetResolver>(MockBehavior.Strict);
        modelResolver
            .Setup(x => x.Resolve(model))
            .Returns(CreatePlaceholderAsset(model));

        var result = new VariantMeshCompositionResolver(packFileService.Object, modelResolver.Object).Resolve(root);

        Assert.That(result.HasRenderableContent, Is.True);
        var selectedChild = result.Root!.Slots.Single().SelectedChild;
        Assert.That(selectedChild, Is.Not.Null);
        Assert.That(selectedChild!.ResolvedModelReference!.ModelAsset!.InputFile, Is.SameAs(model));
        Assert.That(result.Diagnostics, Is.Empty);
    }

    [Test]
    public void DoesNotResolveCandidateRelativeToDefinitionFolder()
    {
        var root = PackFile.CreateFromASCII("Models\\Root.variantmeshdefinition", """
            <VARIANT_MESH>
              <SLOT name="child">
                <VARIANT_MESH_REFERENCE definition="Child.rigid_model_v2" />
              </SLOT>
            </VARIANT_MESH>
            """);
        var nestedCandidate = PackFile.CreateFromASCII("Models\\Child.rigid_model_v2", "child");
        var packFileService = CreatePackFileService(root, nestedCandidate);
        var modelResolver = new Mock<IModelAssetResolver>(MockBehavior.Strict);

        var result = new VariantMeshCompositionResolver(packFileService.Object, modelResolver.Object).Resolve(root);

        Assert.That(result.HasRenderableContent, Is.False);
        Assert.That(modelResolver.Invocations, Is.Empty,
            "Root-relative lookup must not reinterpret a missing candidate as relative to the VMD folder.");
        Assert.That(result.Diagnostics.Any(x => x.Contains("Child.rigid_model_v2", StringComparison.OrdinalIgnoreCase)), Is.True);
    }

    [Test]
    public void ResolvesTrackedShieldVariantMeshDefinition()
    {
        var packFileService = PackFileServiceTestHelper.CreateFromFolder(_romePack);
        var definition = packFileService.FindFile(@"variantmeshes\_variantmodels\man\shield\celtic_oval_patterns.variantmeshdefinition");
        Assert.That(definition, Is.Not.Null);

        var result = new VariantMeshCompositionResolver(packFileService, new ModelAssetResolver(packFileService)).Resolve(definition!);

        Assert.That(result.HasRenderableContent, Is.True);
        Assert.That(result.Root!.Slots, Has.Count.EqualTo(1));
        Assert.That(result.Root.Slots[0].SelectedChild, Is.Not.Null);

        // The tracked slot contains an inline VARIANT_MESH node whose model
        // attribute is represented by ResolvedModelReference.  The exporter
        // intentionally traverses that node before its slot children.
        var selectedChild = result.Root.Slots[0].SelectedChild!;
        Assert.That(selectedChild.ResolvedModelReference, Is.Not.Null);
        Assert.That(selectedChild.ResolvedModelReference!.ModelAsset, Is.Not.Null);
        Assert.That(selectedChild.ResolvedModelReference.ModelAsset!.FirstLod, Is.Not.Empty);
    }

    [Test]
    public void PrefersInlineMeshBeforeExternalReference()
    {
        var inlineModel = PackFile.CreateFromASCII("inline.rigid_model_v2", "inline");
        var externalModel = PackFile.CreateFromASCII("external.rigid_model_v2", "external");
        var root = PackFile.CreateFromASCII("root.variantmeshdefinition", """
            <VARIANT_MESH>
              <SLOT name="weapon">
                <VARIANT_MESH model="inline.rigid_model_v2" />
                <VARIANT_MESH_REFERENCE definition="external.rigid_model_v2" />
              </SLOT>
            </VARIANT_MESH>
            """);

        var packFileService = CreatePackFileService(root, inlineModel, externalModel);
        var modelResolver = new Mock<IModelAssetResolver>(MockBehavior.Strict);
        modelResolver.Setup(x => x.Resolve(inlineModel)).Returns(CreatePlaceholderAsset(inlineModel));

        var result = new VariantMeshCompositionResolver(packFileService.Object, modelResolver.Object).Resolve(root);

        Assert.That(result.HasRenderableContent, Is.True);
        Assert.That(result.Root!.Slots[0].SelectedChild!.ResolvedModelReference!.ModelAsset!.InputFile, Is.SameAs(inlineModel));
        Assert.That(modelResolver.Invocations.Count(x => x.Method.Name == nameof(IModelAssetResolver.Resolve)), Is.EqualTo(1));
        Assert.That(result.Root.Slots[0].CandidateOutcomes.Any(x
            => x.Kind == VariantMeshCandidateKind.InlineMesh
               && x.Reason == VariantMeshCandidateSelectionReason.Selected), Is.True);
    }

    [Test]
    public void RejectsInvalidCandidateExtensionWithTypedReason()
    {
        var root = PackFile.CreateFromASCII("root.variantmeshdefinition", """
            <VARIANT_MESH>
              <SLOT name="weapon">
                <VARIANT_MESH_REFERENCE definition="bad.invalid" />
              </SLOT>
            </VARIANT_MESH>
            """);

        var packFileService = CreatePackFileService(root);
        var result = new VariantMeshCompositionResolver(packFileService.Object, new Mock<IModelAssetResolver>().Object).Resolve(root);

        Assert.That(result.HasRenderableContent, Is.False);
        Assert.That(result.ResolutionDiagnostics.Any(x => x.Code == ResolutionDiagnosticCode.UnsupportedModelInput), Is.True);
        Assert.That(result.CandidateOutcomes.Any(x
            => x.Kind == VariantMeshCandidateKind.ExternalReference
               && x.Reason == VariantMeshCandidateSelectionReason.UnsupportedExtension), Is.True);
    }

    [Test]
    public void TrackedShieldCompositionCreatesRmv2SceneNodes()
    {
        var packFileService = PackFileServiceTestHelper.CreateFromFolder(_romePack);
        var definition = packFileService.FindFile(@"variantmeshes\_variantmodels\man\shield\celtic_oval_patterns.variantmeshdefinition");
        Assert.That(definition, Is.Not.Null);

        var modelResolver = new ModelAssetResolver(packFileService);
        var composition = new VariantMeshCompositionResolver(packFileService, modelResolver).Resolve(definition!);
        var asset = composition.Root?.Slots
            .Select(x => x.SelectedChild?.ResolvedModelReference?.ModelAsset)
            .FirstOrDefault(x => x != null);
        Assert.That(asset, Is.Not.Null);

        var settings = PackFileServiceTestHelper.CreateSettings();
        var resourceLibrary = new Mock<IScopedResourceLibrary>();
        var materialFactory = new CapabilityMaterialFactory(settings, resourceLibrary.Object, packFileService);
        var meshBuilder = new MeshBuilderService(new TestGeometryGraphicsContextFactory());
        var nodeLoader = new Rmv2ModelNodeLoader(
            meshBuilder,
            packFileService,
            materialFactory,
            new Mock<IStandardDialogs>().Object,
            MockScopedLogger.Create(),
            modelResolver);

        var lodNodes = nodeLoader.CreateModelNodesFromAsset(asset!, packFileService.GetFullPath(asset!.GeometryFile), false);

        Assert.That(lodNodes, Is.Not.Empty);
        Assert.That(lodNodes[0].Name, Is.EqualTo("Lod 0"));
    }

    private static Mock<IPackFileService> CreatePackFileService(params PackFile[] files)
    {
        var byPath = files.ToDictionary(x => Normalize(x.Name), StringComparer.OrdinalIgnoreCase);
        var mock = new Mock<IPackFileService>(MockBehavior.Loose);
        mock.Setup(x => x.FindFile(It.IsAny<string>(), It.IsAny<IPackFileContainer?>()))
            .Returns((string path, IPackFileContainer? _) => byPath.GetValueOrDefault(Normalize(path)));
        mock.Setup(x => x.GetFullPath(It.IsAny<PackFile>(), It.IsAny<IPackFileContainer?>()))
            .Returns((PackFile file, IPackFileContainer? _) => files.First(x => ReferenceEquals(x, file)).Name);
        return mock;
    }

    private static ResolvedModelAsset CreatePlaceholderAsset(PackFile file)
    {
        var model = new RmvModel
        {
            Material = new WeightedMaterial(),
            Mesh = new RmvMesh { VertexList = [], IndexList = [] }
        };
        var header = new RmvFileHeader { Version = RmvVersionEnum.RMV2_V6, LodCount = 1 };
        header.SkeletonName = string.Empty;
        var rmv = new RmvFile
        {
            Header = header,
            ModelList = new[] { new[] { model } },
            LodHeaders = new[] { LodHeaderFactory.Create().CreateEmpty(RmvVersionEnum.RMV2_V6, 0, 0, 0) }
        };
        var part = new ResolvedModelPart(0, 0, model, ResolvedModelMaterial.Create(model.Material));
        return new(file, file, null, null, rmv, new[] { new[] { part } }, []);
    }

    private static string Normalize(string path)
        => path.Replace('/', '\\').Trim().ToLowerInvariant();
}
