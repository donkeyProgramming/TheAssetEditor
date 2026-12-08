using GameWorld.Core.Rendering.Materials;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using GameWorld.Core.Test.TestUtility;
using GameWorld.Core.Test.Vfx;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;
using Shared.TestUtility;

namespace GameWorld.Core.Test.Services
{
    internal class MissingTextureResolverTests
    {
        static IPackFileService CreatePack(params string[] fileNames)
        {
            var pfs = TestPackFileService.Create(enforceGameFilesMustBeLoaded: false);
            var container = pfs.CreateNewPackFileContainer("textures", PackFileVersion.PFH5, PackFileCAType.MOD, true)!;
            pfs.AddFilesToPack(container, fileNames.Select(x => new NewPackFileEntry("tex", PackFile.CreateFromBytes(x, [1]))).ToList());
            return pfs;
        }

        static IRmvMaterial CreateWh2Material()
        {
            var material = RmvMaterialHelper.Create(ModelMaterialEnum.weighted);
            material.SetTexture(TextureType.Diffuse, "tex/ram_diffuse.dds");
            material.SetTexture(TextureType.Specular, "tex/test_black.dds");
            material.SetTexture(TextureType.Gloss, "tex/ram_gloss_map.dds");
            return material;
        }

        static MetalRoughCapability CreateWh3Capability(IPackFileService pfs, IRmvMaterial rmvMaterial, WsModelMaterialFile? wsMaterial = null)
        {
            var factory = new CapabilityMaterialFactory(new ApplicationSettingsService(GameTypeEnum.Warhammer3), null!, pfs);
            return factory.Create(rmvMaterial, wsMaterial).GetCapability<MetalRoughCapability>();
        }

        [Test]
        public void Wh2Names_AreReplacedByTheWh3TexturesInThePacks()
        {
            var capability = CreateWh3Capability(CreatePack("ram_base_colour.dds", "ram_material_map.dds"), CreateWh2Material());

            Assert.That(capability.BaseColour.UseTexture, Is.True);
            Assert.That(capability.BaseColour.TexturePath, Is.EqualTo("tex/ram_base_colour.dds"));
            Assert.That(capability.MaterialMap.UseTexture, Is.True);
            Assert.That(capability.MaterialMap.TexturePath, Is.EqualTo("tex/ram_material_map.dds"));
        }

        [Test]
        public void Wh2Names_AreLeftAloneWhenThePacksHoldNoWh3Textures()
        {
            var capability = CreateWh3Capability(CreatePack("ram_diffuse.dds"), CreateWh2Material());

            Assert.That(capability.BaseColour.UseTexture, Is.False);
            Assert.That(capability.BaseColour.TexturePath, Is.Empty);
            Assert.That(capability.MaterialMap.UseTexture, Is.False);
        }

        [Test]
        public void ATextureTheMaterialNames_IsKept()
        {
            var wsMaterial = new WsModelMaterialFile { Textures = new() { [TextureType.BaseColour] = "tex/own_base_colour.dds" } };

            var capability = CreateWh3Capability(CreatePack("ram_base_colour.dds", "own_base_colour.dds"), CreateWh2Material(), wsMaterial);

            Assert.That(capability.BaseColour.TexturePath, Is.EqualTo("tex/own_base_colour.dds"));
        }

        [Test]
        public void EffectiveTextures_HoldTheWh3TexturesInsteadOfTheWh2Ones()
        {
            var pfs = CreatePack("ram_base_colour.dds", "ram_material_map.dds");

            var textures = ResolvedModelMaterial.Create(CreateWh2Material(), packFileService: pfs).Textures;

            Assert.That(textures, Is.EquivalentTo(new Dictionary<TextureType, string>
            {
                [TextureType.BaseColour] = "tex/ram_base_colour.dds",
                [TextureType.MaterialMap] = "tex/ram_material_map.dds",
            }));
        }

        // The ram has no wsmodel; the domes' wsmodels give one part a material with texture lists, whose layers are
        // plaster walls and the metal roof the rmv2 names
        [TestCase(@"rigidmodels\buildings\ksl_batteringram\ksl_batteringram_piece01_destruct01_anim.rigid_model_v2")]
        [TestCase(@"rigidmodels\buildings\ksl_batteringram\ksl_batteringram_piece01_destruct02.rigid_model_v2")]
        [TestCase(@"rigidmodels\buildings\ksl_hero_dome_01\ksl_hero_dome_01_piece01_destruct01.rigid_model_v2")]
        [TestCase(@"rigidmodels\buildings\ksl_hero_dome_02\ksl_hero_dome_02_piece01_destruct01.rigid_model_v2")]
        [TestCase(@"rigidmodels\buildings\ksl_hero_dome_03\ksl_hero_dome_03_piece01_destruct01.rigid_model_v2")]
        public void VanillaKislevModels_FindTheirTextures(string path)
        {
            using var packs = VanillaPacks.Load("models2.pack", "models3.pack", "models2e_dds.pack", "warmachines_dds.pack", "models2_dds.pack", "models2a_dds.pack", "models2b_dds.pack", "models2c_dds.pack", "models2d_dds.pack", "models3_dds.pack");
            using var scope = packs.Runner.ServiceProvider.CreateScope();
            var pfs = packs.Runner.PackFileService;
            var model = ModelFactory.Create().Load(pfs.FindFile(path)!.DataSource.ReadData());

            var meshes = scope.ServiceProvider.GetRequiredService<Rmv2ModelNodeLoader>()
                .CreateModelNodesFromFile(model, path, false)
                .SelectMany(x => x.Children.OfType<Rmv2MeshNode>())
                .ToList();

            Assert.That(meshes, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var mesh in meshes)
                {
                    var capability = mesh.Material.GetCapability<MetalRoughCapability>();
                    TestContext.Out.WriteLine($"{mesh.Name} {mesh.RmvMaterial.MaterialId} alpha={capability.UseAlpha} {capability.BaseColour.TexturePath}");
                    foreach (var texture in new[] { capability.BaseColour, capability.MaterialMap, capability.NormalMap })
                        Assert.That(texture.UseTexture && pfs.FindFile(texture.TexturePath) != null, $"{mesh.Name} {texture.Type}: '{texture.TexturePath}'");
                }
            });
        }
    }
}
