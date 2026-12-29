using System.Xml;
using Shared.GameFormats.Vmd;

namespace GameWorld.Core.Test.GameFormats;

public class VariantMeshDefinitionLoaderTests
{
    static string Vmd(string model, string extra = "") =>
        $"<VARIANT_MESH model=\"{model}\"{extra}><SLOT name=\"HEAD\" /></VARIANT_MESH>";

    // Every load shares one serializer
    [Test]
    public void Load_FromSeveralThreads_GivesEachFileItsOwnContent()
    {
        var models = Enumerable.Range(0, 500).Select(i => $"model_{i}.rigid_model_v2").ToArray();

        var loaded = models.AsParallel().AsOrdered().Select(x => VariantMeshDefinitionLoader.Load(Vmd(x))).ToArray();

        Assert.That(loaded.Select(x => x.ModelReference), Is.EqualTo(models));
    }

    [Test]
    public void Load_OnlyRefusesUnknownDataWhenStrict()
    {
        var content = Vmd("a.rigid_model_v2", " unknown=\"1\"");

        var error = Assert.Catch(() => VariantMeshDefinitionLoader.Load(content, strict: true));

        Assert.That(error!.GetBaseException(), Is.InstanceOf<XmlException>());
        Assert.That(VariantMeshDefinitionLoader.Load(content).ModelReference, Is.EqualTo("a.rigid_model_v2"));
    }
}
