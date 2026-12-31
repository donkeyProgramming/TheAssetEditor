using System.Threading;
using DawnOfWar4.AssetPipeline;
using Editors.DawnOfWar4Reference;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Settings;
using Shared.Ui.BaseDialogs.PackFileTree;
using Test.TestingUtility.Shared;

namespace Test.DawnOfWar4Reference;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class D4PluginTests
{
    [Test]
    public void PluginRegistersInterceptorAndTooltipProvider()
    {
        using var runner = new AssetEditorTestRunner([new DawnOfWar4ReferencePlugin()]);
        var interceptors = runner.ServiceProvider.GetServices<IFileOpenInterceptor>().ToArray();
        var tooltips = runner.ServiceProvider.GetServices<IPackFileTooltipProvider>().ToArray();

        Assert.That(interceptors.Any(x => x.CanOpen(PackFile.CreateFromBytes("test.d4mesh", []), "test.d4mesh")), Is.True);
        Assert.That(tooltips.Any(x => x.CanDescribe("Textures\\test.d4texture")), Is.True);
    }

    [Test]
    public void DescriptorTooltipDisplaysTextureMetadata()
    {
        using var runner = new AssetEditorTestRunner([new DawnOfWar4ReferencePlugin()]);
        var tooltip = runner.ServiceProvider.GetServices<IPackFileTooltipProvider>().First(x => x.CanDescribe("test.d4texture"));
        var descriptor = new D4ReferenceAssetDescriptor(1, new D4AssetId("base", "Addressables/Base/test.bundle", "CAB-test", 5, 28), "Texture2D", "Example", 256, 128, 10, 9);
        var file = PackFile.CreateFromBytes("test.d4texture", descriptor.Serialize());

        var text = tooltip.GetTooltip(file, "test.d4texture")?.ToString();

        Assert.That(text, Does.Contain("Example").And.Contain("256 × 128").And.Contain("Texture format: 10").And.Contain("Mip count: 9"));
    }

    [Test]
    public void TreeEntriesPreserveSharedIndexIdentityAndMetadata()
    {
        var mesh = new D4IndexedAsset(new D4AssetId("base", "test.bundle", "CAB-test", 1, 43), "Example Mesh");
        var texture = new D4IndexedAsset(new D4AssetId("base", "test.bundle", "CAB-test", 2, 28), "Example Texture", 64, 32, 10, 7);

        var entries = D4ReferenceTreeBuilder.BuildEntries([mesh, texture]);

        Assert.That(entries.Select(x => x.DirectoyPath), Is.EqualTo(new[] { "Meshes", "Hierarchies", "Textures" }));
        var descriptors = entries.Select(x => D4ReferenceAssetDescriptor.Deserialize(x.PackFile.DataSource.ReadData())).ToArray();
        Assert.That(descriptors[0].Id, Is.EqualTo(mesh.Id));
        Assert.That(descriptors[1].TypeName, Is.EqualTo("Hierarchy"));
        Assert.That(descriptors[1].Id, Is.EqualTo(mesh.Id));
        Assert.That(descriptors[2].MipCount, Is.EqualTo(7));
        Assert.That(descriptors[2].Width, Is.EqualTo(64));
    }

    [Test]
    public void OlderTextureDescriptorsShowUnknownMipCount()
    {
        using var runner = new AssetEditorTestRunner([new DawnOfWar4ReferencePlugin()]);
        var tooltip = runner.ServiceProvider.GetServices<IPackFileTooltipProvider>().First(x => x.CanDescribe("test.d4texture"));
        var descriptor = new D4ReferenceAssetDescriptor(1, new D4AssetId("base", "test.bundle", "CAB-test", 5, 28), "Texture2D", "Example");
        var file = PackFile.CreateFromBytes("test.d4texture", descriptor.Serialize());

        Assert.That(tooltip.GetTooltip(file, "test.d4texture")?.ToString(), Does.Contain("Mip count: unknown"));
    }

    [Test]
    public void DescriptorDoubleClickOpensKitbashAndCleansTransientContainer_WhenDemoIsAvailable()
    {
        var gameRoot = Environment.GetEnvironmentVariable("DOW4_DEMO_ROOT")
            ?? @"C:\Program Files (x86)\Steam\steamapps\common\Warhammer 40,000 Dawn of War IV Demo";
        var id = new D4AssetId("base", "Addressables/Base/8552cf51b39d9bbb90213a71dd8353d2.bundle", "CAB-7e6947f3556b95c6305b7eea286cfda9", 5693848521131735481, 43);
        if (!File.Exists(Path.Combine(gameRoot, id.BundleRelativePath)))
            Assert.Ignore("The optional local DOW4 demo fixture is not installed.");

        using var runner = new AssetEditorTestRunner([new DawnOfWar4ReferencePlugin()]);
        runner.ServiceProvider.GetRequiredService<ApplicationSettingsService>()
            .GetPluginSettings<D4ReferenceSettings>("dawn-of-war-4-reference").GameInstallPath = gameRoot;
        var descriptor = new D4ReferenceAssetDescriptor(1, id, "Mesh", "admechskull");
        var referenceFile = PackFile.CreateFromBytes("admechskull.d4mesh", descriptor.Serialize());
        runner.PackFileService.MountVirtualContainer(new VirtualPackFileContainerOptions(
            "Reference", PackFileContainerType.ExternalReference, true, true,
            [new NewPackFileEntry("Meshes", referenceFile)]));

        runner.ServiceProvider.GetRequiredService<EditorOpenFileService>().OpenFile(referenceFile);

        var editorManager = runner.ServiceProvider.GetRequiredService<IEditorManager>();
        var editor = editorManager.GetCurrentEditor();
        Assert.That(editor, Is.Not.Null);
        Assert.That(editor!.GetType().Name, Is.EqualTo("KitbasherViewModel"));
        var transient = runner.PackFileService.GetAllPackfileContainers().Single(x => x.ContainerType == PackFileContainerType.Transient);
        Assert.That(((IPackFileContainerPresentation)transient).ShowInFileExplorer, Is.False);
        var opened = ((IFileEditor)editor).CurrentFile;
        Assert.That(runner.PackFileService.GetPackFileContainer(opened), Is.SameAs(transient));

        editorManager.CloseEditor(editor);
        Assert.That(runner.PackFileService.GetAllPackfileContainers(), Does.Not.Contain(transient));
    }
}
