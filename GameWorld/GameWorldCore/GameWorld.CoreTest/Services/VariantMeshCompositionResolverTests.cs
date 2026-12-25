using System.IO;
using GameWorld.Core.Services;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.TestUtility;
using Test.TestingUtility.TestUtility;

namespace GameWorld.Core.Test.Services;

public class VariantMeshCompositionResolverTests
{
    private readonly string _romePack = PathHelper.GetDataFolder("Data\\Rome_Man_And_Shield_Pack");

    [Test]
    public void SelectsFirstCandidateThatLoadsSuccessfully()
    {
        var first = PackFile.CreateFromBytes("first.rigid_model_v2", [0, 1, 2]);
        var second = CreateModel("second.rigid_model_v2");
        var skipped = CreateModel("third.rigid_model_v2");
        var root = PackFile.CreateFromASCII("root.variantmeshdefinition", """
            <VARIANT_MESH>
              <SLOT name="weapon" attach_point="hand">
                <VARIANT_MESH_REFERENCE definition="first.rigid_model_v2" />
                <VARIANT_MESH_REFERENCE definition="second.rigid_model_v2" />
                <VARIANT_MESH_REFERENCE definition="third.rigid_model_v2" />
              </SLOT>
            </VARIANT_MESH>
            """);

        var packFileService = CreatePackFileService(root, first, second, skipped);

        var result = new VariantMeshCompositionResolver(packFileService.Object).Resolve(root);

        Assert.That(result.HasRenderableContent, Is.True);
        Assert.That(result.Root!.Slots, Has.Count.EqualTo(1));
        Assert.That(result.Root.Slots[0].AttachmentPoint, Is.EqualTo("hand"));
        Assert.That(result.Root.Slots[0].SelectedChild!.SourceFile, Is.SameAs(second));
        Assert.That(result.Diagnostics.Any(x => x.Contains(first.Name, StringComparison.OrdinalIgnoreCase)
            && x.Contains("could not be loaded", StringComparison.OrdinalIgnoreCase)), Is.True);
        VerifyNotLookedUp(packFileService, skipped);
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
        var result = new VariantMeshCompositionResolver(packFileService.Object).Resolve(root);

        Assert.That(result.HasRenderableContent, Is.False);
        Assert.That(result.Diagnostics.Any(x => x.Contains("cycle", StringComparison.OrdinalIgnoreCase)), Is.True);
        Assert.That(result.Diagnostics.Any(x => x.Contains("root.variantmeshdefinition", StringComparison.OrdinalIgnoreCase)), Is.True);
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
        var model = CreateModel("Models\\Body.rigid_model_v2");
        var packFileService = CreatePackFileService(root, child, model);

        var result = new VariantMeshCompositionResolver(packFileService.Object).Resolve(root);

        Assert.That(result.HasRenderableContent, Is.True);
        var selectedChild = result.Root!.Slots.Single().SelectedChild;
        Assert.That(selectedChild, Is.Not.Null);
        Assert.That(selectedChild!.ResolvedModelReference!.SourceFile, Is.SameAs(model));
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
        var nestedCandidate = CreateModel("Models\\Child.rigid_model_v2");
        var packFileService = CreatePackFileService(root, nestedCandidate);

        var result = new VariantMeshCompositionResolver(packFileService.Object).Resolve(root);

        Assert.That(result.HasRenderableContent, Is.False);
        VerifyNotLookedUp(packFileService, nestedCandidate);
        Assert.That(result.Diagnostics.Any(x => x.Contains("Child.rigid_model_v2", StringComparison.OrdinalIgnoreCase)), Is.True);
    }

    [Test]
    public void ResolvesTrackedShieldVariantMeshDefinition()
    {
        var packFileService = PackFileServiceTestHelper.CreateFromFolder(_romePack);
        var definition = packFileService.FindFile(@"variantmeshes\_variantmodels\man\shield\celtic_oval_patterns.variantmeshdefinition");
        Assert.That(definition, Is.Not.Null);

        var result = new VariantMeshCompositionResolver(packFileService).Resolve(definition!);

        Assert.That(result.HasRenderableContent, Is.True);
        Assert.That(result.Root!.Slots, Has.Count.EqualTo(1));
        Assert.That(result.Root.Slots[0].SelectedChild, Is.Not.Null);

        // The tracked slot contains an inline VARIANT_MESH node whose model
        // attribute is represented by ResolvedModelReference.  The exporter
        // intentionally traverses that node before its slot children.
        var selectedChild = result.Root.Slots[0].SelectedChild!;
        Assert.That(selectedChild.ResolvedModelReference, Is.Not.Null);
        Assert.That(selectedChild.ResolvedModelReference!.HasRenderableContent, Is.True);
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

    private static PackFile CreateModel(string name)
    {
        var path = PathHelper.GetDataFile(Path.Combine("Ion_Pack", "ION_head.rigid_model_v2"));
        return PackFile.CreateFromBytes(name, File.ReadAllBytes(path));
    }

    private static void VerifyNotLookedUp(Mock<IPackFileService> service, PackFile candidate)
    {
        service.Verify(x => x.FindFile(It.Is<string>(path => Normalize(path) == Normalize(candidate.Name)),
            It.IsAny<IPackFileContainer?>()), Times.Never);
    }

    private static string Normalize(string path)
        => path.Replace('/', '\\').Trim().ToLowerInvariant();
}
