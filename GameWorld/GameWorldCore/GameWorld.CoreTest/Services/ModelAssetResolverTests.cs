using GameWorld.Core.Test.TestUtility;
using GameWorld.Core.Services;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;
using Shared.Core.PackFiles.Models;
using Moq;
using Shared.Core.Games;
using Shared.Core.Settings;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Materials;
using GameWorld.Core.Rendering.Materials.Shaders;

namespace GameWorld.Core.Test.Services;

public class ModelAssetResolverTests
{
    [Test]
    public void EffectiveMaterialUsesWsModelTexturesAndKeepsRmvFallbacks()
    {
        var rmvMaterial = RmvMaterialHelper.Create(ModelMaterialEnum.weighted);
        rmvMaterial.SetTexture(TextureType.Diffuse, "textures/rmv_diffuse.dds");
        rmvMaterial.SetTexture(TextureType.Normal, "textures/rmv_normal.dds");

        var wsMaterial = new WsModelMaterialFile
        {
            Alpha = true,
            Textures = new Dictionary<TextureType, string>
            {
                [TextureType.Diffuse] = "textures/ws_diffuse.dds"
            }
        };

        var resolved = ResolvedModelMaterial.Create(rmvMaterial, wsMaterial, "materials/body.material");

        Assert.That(resolved.UsesWsModelMaterial, Is.True);
        Assert.That(resolved.Alpha, Is.True);
        Assert.That(resolved.WsModelMaterialPath, Is.EqualTo("materials/body.material"));
        Assert.That(resolved.Textures[TextureType.Diffuse], Is.EqualTo("textures/ws_diffuse.dds"));
        Assert.That(resolved.Textures[TextureType.Normal], Is.EqualTo("textures/rmv_normal.dds"));
    }

    [Test]
    public void EffectiveMaterialWithoutWsModelUsesRmvTextures()
    {
        var rmvMaterial = RmvMaterialHelper.Create(ModelMaterialEnum.weighted);
        rmvMaterial.SetTexture(TextureType.Diffuse, "textures/rmv_diffuse.dds");

        var resolved = ResolvedModelMaterial.Create(rmvMaterial);

        Assert.That(resolved.UsesWsModelMaterial, Is.False);
        Assert.That(resolved.Alpha, Is.False);
        Assert.That(resolved.Textures[TextureType.Diffuse], Is.EqualTo("textures/rmv_diffuse.dds"));
    }

    [TestCase(0, false)]
    [TestCase(1, true)]
    public void EffectiveMaterialUsesRmvWeightedAlpha(int alphaValue, bool expectedAlpha)
    {
        var rmvMaterial = (WeightedMaterial)RmvMaterialHelper.Create(ModelMaterialEnum.weighted);
        rmvMaterial.IntParams.Set(WeightedParamterIds.IntParams_Alpha_index, alphaValue);

        var resolved = ResolvedModelMaterial.Create(rmvMaterial);

        Assert.That(resolved.HasExplicitAlpha, Is.True);
        Assert.That(resolved.Alpha, Is.EqualTo(expectedAlpha));
    }

    [Test]
    public void WsModelAlphaOverridesRmvWeightedAlpha()
    {
        var rmvMaterial = (WeightedMaterial)RmvMaterialHelper.Create(ModelMaterialEnum.weighted);
        rmvMaterial.IntParams.Set(WeightedParamterIds.IntParams_Alpha_index, 1);

        var resolved = ResolvedModelMaterial.Create(rmvMaterial, new WsModelMaterialFile { Alpha = false });

        Assert.That(resolved.HasExplicitAlpha, Is.True);
        Assert.That(resolved.Alpha, Is.False);
    }

    [Test]
    public void EffectiveMaterialLeavesUnknownRmvAlphaSafe()
    {
        var resolved = ResolvedModelMaterial.Create(RmvMaterialHelper.Create(ModelMaterialEnum.custom_terrain));

        Assert.That(resolved.HasExplicitAlpha, Is.False);
        Assert.That(resolved.Alpha, Is.False);
    }

    [Test]
    public void ResolvedModelAssetCompatibilityConstructorsExposeTypedDiagnostics()
    {
        var rmvMaterial = RmvMaterialHelper.Create(ModelMaterialEnum.weighted);
        var model = new RmvModel
        {
            Material = rmvMaterial,
            Mesh = new RmvMesh { VertexList = [], IndexList = [] }
        };
        var header = new RmvFileHeader { Version = RmvVersionEnum.RMV2_V6, LodCount = 1 };
        header.SkeletonName = string.Empty;
        var rmv = new RmvFile
        {
            Header = header,
            ModelList = new[] { new[] { model } },
            LodHeaders = []
        };
        var input = PackFile.CreateFromASCII("test.rigid_model_v2", "test");
        var part = new ResolvedModelPart(0, 0, model, ResolvedModelMaterial.Create(rmvMaterial));
        var stringDiagnostic = "RMV2 LOD 0, part 0 has an unsupported mesh/layout and may be skipped.";

        var resolved = new ResolvedModelAsset(input, input, null, null, rmv, [new[] { part }], [stringDiagnostic],
            [new ResolutionDiagnostic(ResolutionDiagnosticCode.UnsupportedRmv2Mesh, stringDiagnostic, ResolutionDiagnosticSeverity.Warning, null, 0, 0)]);

        Assert.That(resolved.ResolutionState, Is.EqualTo(ResolutionState.PartiallyResolved));
        Assert.That(resolved.ResolutionDiagnostics[0].Code, Is.EqualTo(ResolutionDiagnosticCode.UnsupportedRmv2Mesh));
        Assert.That(resolved.Diagnostics, Has.Count.EqualTo(1));
    }

    [TestCase("unit.rigid_model_v2", ModelAssetType.Rmv2)]
    [TestCase("unit.wsmodel", ModelAssetType.WsModel)]
    [TestCase("unit.variantmeshdefinition", ModelAssetType.VariantMeshDefinition)]
    [TestCase("unit.txt", ModelAssetType.Unsupported)]
    public void AssetTypeClassifierClassifiesSupportedFormats(string name, ModelAssetType expected)
    {
        var file = PackFile.CreateFromASCII(name, "test");

        var result = new ModelAssetTypeClassifier().Classify(file);

        Assert.That(result, Is.EqualTo(expected));
    }

    [Test]
    public void PipelineComposesGeometryAndLodPartMaterialStages()
    {
        var rmvMaterial = RmvMaterialHelper.Create(ModelMaterialEnum.weighted);
        var model = new RmvModel
        {
            Material = rmvMaterial,
            Mesh = new RmvMesh { VertexList = [], IndexList = [] }
        };
        var header = new RmvFileHeader { Version = RmvVersionEnum.RMV2_V6, LodCount = 1 };
        header.SkeletonName = string.Empty;
        var rmv = new RmvFile
        {
            Header = header,
            ModelList = new[] { new[] { model } },
            LodHeaders = []
        };
        var input = PackFile.CreateFromASCII("test.rigid_model_v2", "test");
        var geometry = new ResolvedGeometryAsset(
            input,
            input,
            null,
            null,
            rmv,
            [],
            []);
        var part = new ResolvedModelPart(0, 0, model, ResolvedModelMaterial.Create(rmvMaterial));
        var materials = new ResolvedModelMaterials([new[] { part }], []);

        var classifier = new Mock<IModelAssetTypeClassifier>();
        classifier.Setup(x => x.Classify(input)).Returns(ModelAssetType.Rmv2);
        var geometryStage = new Mock<IModelGeometryResolutionStage>();
        geometryStage.Setup(x => x.Resolve(input)).Returns(geometry);
        var materialStage = new Mock<ILodPartMaterialResolutionStage>();
        materialStage.Setup(x => x.Resolve(rmv, null, null)).Returns(materials);

        var result = new ModelAssetResolutionPipeline(classifier.Object, geometryStage.Object, materialStage.Object).Resolve(input);

        Assert.That(result.Model, Is.SameAs(rmv));
        Assert.That(result.PartsByLod, Has.Count.EqualTo(1));
        Assert.That(result.ResolutionState, Is.EqualTo(ResolutionState.Resolved));
        geometryStage.Verify(x => x.Resolve(input), Times.Once);
        materialStage.Verify(x => x.Resolve(rmv, null, null), Times.Once);
    }

    [Test]
    public void CapabilityShaderSelectorChoosesEmissiveAndAdvancedPolicies()
    {
        var selector = new CapabilityShaderSelector();
        var emissiveWs = new WsModelMaterialFile { ShaderPath = "shaders/weighted4_character_emissive.xml.shader" };
        var emissive = selector.Select(Game.Warhammer3, RmvMaterialHelper.Create(ModelMaterialEnum.weighted), emissiveWs);

        var advancedRmv = RmvMaterialHelper.Create(ModelMaterialEnum.weighted_decal_dirtmap).SetDecalAndDirt(true, true);
        var advanced = selector.Select(Game.Rome2, advancedRmv, null);

        Assert.That(emissive, Is.EqualTo(CapabilityMaterialsEnum.MetalRoughPbr_Emissive));
        Assert.That(advanced, Is.EqualTo(CapabilityMaterialsEnum.SpecGlossPbr_Advanced));
    }

    [Test]
    public void EffectiveModelMaterialResolverSeparatesTexturesAndShaderPolicy()
    {
        var rmvMaterial = RmvMaterialHelper.Create(ModelMaterialEnum.weighted);
        rmvMaterial.SetTexture(TextureType.Normal, "textures/rmv_normal.dds");
        var wsMaterial = new WsModelMaterialFile
        {
            Alpha = false,
            ShaderPath = "shaders/weighted4_character.xml.shader",
            Textures = new Dictionary<TextureType, string>
            {
                [TextureType.Normal] = "textures/ws_normal.dds"
            }
        };

        var settings = new ApplicationSettingsService(Game.Warhammer3);
        var resolver = new EffectiveModelMaterialResolver(settings, new ModelTexturePathResolver(), new CapabilityShaderSelector());
        var effective = resolver.Resolve(rmvMaterial, wsMaterial, "materials/body.material");

        Assert.That(effective.ResolvedTexturePaths[TextureType.Normal], Is.EqualTo("textures/ws_normal.dds"));
        Assert.That(effective.ShaderPolicy, Is.EqualTo(CapabilityMaterialsEnum.MetalRoughPbr_Default));
        Assert.That(effective.WsModelMaterialPath, Is.EqualTo("materials/body.material"));
        Assert.That(effective.Alpha, Is.False);
    }

    [Test]
    public void TextureResolution_ReportsOrderedTypedOutcomes()
    {
        var rmvMaterial = RmvMaterialHelper.Create(ModelMaterialEnum.weighted);
        rmvMaterial.SetTexture(TextureType.Normal, "textures/rmv_normal.dds");

        var wsMaterial = new WsModelMaterialFile
        {
            Textures = new Dictionary<TextureType, string>
            {
                [TextureType.Normal] = "textures/ws_normal.dds"
            }
        };

        var resolver = new EffectiveModelMaterialResolver(
            new ApplicationSettingsService(Game.Warhammer3),
            new ModelTexturePathResolver(),
            new CapabilityShaderSelector());

        var wsEffective = resolver.Resolve(rmvMaterial, wsMaterial);
        Assert.That(wsEffective.ResolvedTextures[TextureType.Normal].Source, Is.EqualTo(TextureResolutionSource.WsModelDeclared));

        var materialEffective = resolver.Resolve(rmvMaterial, wsMaterial, "materials/body.material");
        Assert.That(materialEffective.ResolvedTextures[TextureType.Normal].Source, Is.EqualTo(TextureResolutionSource.MaterialDeclared));

        var rmvOnly = resolver.Resolve(rmvMaterial);
        Assert.That(rmvOnly.ResolvedTextures[TextureType.Normal].Source, Is.EqualTo(TextureResolutionSource.Rmv2Embedded));

        var missing = resolver.Resolve(RmvMaterialHelper.Create(ModelMaterialEnum.weighted));
        Assert.That(missing.ResolvedTextures[TextureType.BaseColour].Status, Is.EqualTo(TextureResolutionStatus.Missing));
        Assert.That(missing.ResolvedTextures[TextureType.BaseColour].Source, Is.EqualTo(TextureResolutionSource.MissingNoFallback));
    }
}
