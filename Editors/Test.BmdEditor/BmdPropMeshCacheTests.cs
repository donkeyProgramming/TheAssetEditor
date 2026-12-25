using Editors.BmdEditor;
using Editors.BmdEditor.Services;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.RigidModel;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Test.BmdEditor;

public class BmdPropMeshCacheTests
{
    [Test]
    public void InstancesShareOnlyFirstLodGeometryAndHaveIndependentShaders()
    {
        using var runner = new AssetEditorTestRunner([new BmdEditorPlugin()], Game.FruitOfTheDragon);
        using var scope = runner.ServiceProvider.CreateScope();
        const string name = "ION_head.rigid_model_v2";
        var bytes = File.ReadAllBytes(PathHelper.GetDataFile(Path.Combine("Ion_Pack", name)));
        var pack = runner.CreateOutputPack();
        runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("models", PackFile.CreateFromBytes(name, bytes))]);
        var cache = scope.ServiceProvider.GetRequiredService<BmdPropMeshCache>();
        var model = cache.Get(@"models\" + name);
        Assert.That(model.FailureReason, Is.Null);
        Assert.That(model.Parts, Has.Count.EqualTo(ModelFactory.Create().Load(bytes).ModelList[0].Length));
        var first = cache.CreateInstance(model)[0];
        var second = cache.CreateInstance(model)[0];
        Assert.That(first.Geometry, Is.SameAs(second.Geometry));
        Assert.That(first.Material, Is.Not.SameAs(second.Material));
        first.OnNodeAdded();
        second.OnNodeAdded();
        first.OnNodeRemoved();
        Assert.That(cache.Get(model.Path), Is.SameAs(model));
        second.OnNodeRemoved();
        Assert.That(cache.Get(model.Path), Is.Not.SameAs(model));
        cache.RemoveUnused(true);
    }
}