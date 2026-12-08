using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Services;
using GameWorld.Core.Test.TestUtility;
using Microsoft.Xna.Framework;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.RigidModel.Vertex;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Test.Services
{
    internal class BuildingTextureLayersTests
    {
        static WsModelMaterialFile CreateMaterial() => new("""
            <material>
             <name>building_array_alpha_off.xml</name>
             <shader>shaders/rigid_building_blend.xml.shader</shader>
             <textures>
              <texture><slot version="2">t_xml_diffuse_base</slot><source>tex/stone_base_colour.dds;tex/plaster_base_colour.dds;tex/roof_base_colour.dds</source></texture>
              <texture><slot version="2">t_xml_diffuse_overlay</slot><source>tex/x_base_colour.dds;tex/y_base_colour.dds;tex/z_base_colour.dds</source></texture>
              <texture><slot version="2">t_xml_material_map_base</slot><source>tex/stone_material_map.dds;tex/plaster_material_map.dds;tex/roof_material_map.dds</source></texture>
              <texture><slot version="2">t_xml_normal_base</slot><source>tex/stone_normal.dds;tex/plaster_normal.dds;tex/roof_normal.dds</source></texture>
              <texture><slot version="2">t_xml_mask</slot><source>tex/one_mask.dds</source></texture>
             </textures>
            </material>
            """);

        // Layers are 10 apart in vanilla. The overlay layer comes first, then the base, then how much of the overlay shows.
        static RmvModel CreateModel(string rmvTexture, params (byte Overlay, byte Base, byte Amount)[] colours)
        {
            var material = RmvMaterialHelper.Create(ModelMaterialEnum.weighted);
            material.SetTexture(TextureType.Diffuse, rmvTexture);
            return new RmvModel
            {
                Material = material,
                Mesh = new RmvMesh { VertexList = colours.Select(x => new CommonVertex { Colour = new Vector4(x.Overlay, x.Base, x.Amount, 0) / 255 }).ToArray() },
            };
        }

        [Test]
        public void TextureLists_AreNotReadAsOnePath()
        {
            Assert.That(CreateMaterial().Textures, Is.EquivalentTo(new Dictionary<TextureType, string> { [TextureType.Mask] = "tex/one_mask.dds" }));
        }

        [TestCase("tex/stone_diffuse.dds", "plaster", TestName = "The rmv2's texture is not visible on the mesh: most visible layer")]
        [TestCase("tex/roof_diffuse.dds", "roof", TestName = "The rmv2's texture is visible on the mesh: that layer")]
        public void PickTextures_TakesEveryTextureFromOneLayer(string rmvTexture, string expected)
        {
            var material = CreateMaterial();

            BuildingTextureLayers.PickTextures(material, CreateModel(rmvTexture, (10, 0, 255), (0, 10, 0), (20, 20, 0)));

            Assert.That(material.Textures[TextureType.BaseColour], Is.EqualTo($"tex/{expected}_base_colour.dds"));
            Assert.That(material.Textures[TextureType.MaterialMap], Is.EqualTo($"tex/{expected}_material_map.dds"));
            Assert.That(material.Textures[TextureType.Normal], Is.EqualTo($"tex/{expected}_normal.dds"));
        }

        [Test]
        public void PickTextures_LeavesTheTexturesToTheRmvWhenNoVertexNamesALayer()
        {
            var material = CreateMaterial();

            BuildingTextureLayers.PickTextures(material, CreateModel("tex/stone_diffuse.dds", (255, 255, 0)));

            Assert.That(material.Textures.Keys, Is.EquivalentTo(new[] { TextureType.Mask }));
        }

        [Test]
        public void EditingATexture_StopsTheBlend()
        {
            var wsMaterial = CreateMaterial();
            var model = CreateModel("tex/stone_diffuse.dds", (10, 0, 255));
            BuildingTextureLayers.PickTextures(wsMaterial, model);
            var capability = new MetalRoughCapability();
            capability.Initialize(wsMaterial, model.Material);
            var edited = (MetalRoughCapability)capability.Clone();
            edited.BaseColour.TexturePath = "tex/roof_base_colour.dds";

            Assert.That(capability.BuildingBlend!.Holds(capability.BaseColour, capability.MaterialMap, capability.NormalMap), Is.True);
            Assert.That(edited.BuildingBlend!.Holds(edited.BaseColour, edited.MaterialMap, edited.NormalMap), Is.False);
            Assert.That(capability.AreEqual(capability.Clone()).Result, Is.True);
            Assert.That(capability.AreEqual(edited).Result, Is.False);
        }
    }
}
