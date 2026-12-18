using GameWorld.Core.Rendering.Materials;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Shaders;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using GameWorld.Core.Test.TestUtility;
using Microsoft.Xna.Framework;
using Game = Shared.Core.Games.Game;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.RigidModel.Vertex;
using Shared.GameFormats.WsModel;
using Test.TestingUtility.TestUtility;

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

        // As the scene loader does. The (10, 0, 255) vertices show plaster, the (0, 0, 255) ones stone.
        static Rmv2MeshNode CreateNode((byte, byte, byte) colour, string materialPath = "materials/building.xml.material")
        {
            var wsMaterial = CreateMaterial();
            var model = CreateModel("tex/none_diffuse.dds", colour);
            BuildingTextureLayers.PickTextures(wsMaterial, model);
            var material = new CapabilityMaterialFactory(new ApplicationSettingsService(Game.Warhammer3), null!).Create(model.Material, wsMaterial);
            material.RememberLoadedFrom(materialPath, UiVertexFormat.Static);

            var mesh = MeshTestHelper.CreateTriangleMesh();
            mesh.ChangeVertexType(UiVertexFormat.Static);
            return new Rmv2MeshNode(mesh, model.Material, material, null!);
        }

        static bool IsBlended(Rmv2MeshNode node) => node.Material.KeepsBuildingBlend(node.Geometry.VertexFormat);

        static readonly (string Name, Action<CapabilityMaterial> Edit, Action<CapabilityMaterial> Undo)[] s_edits =
        [
            ("alpha", x => x.GetCapability<MetalRoughCapability>().UseAlpha ^= true, x => x.GetCapability<MetalRoughCapability>().UseAlpha ^= true),
            ("mask", x => x.GetCapability<MetalRoughCapability>().Mask.TexturePath = "tex/other_mask.dds", x => x.GetCapability<MetalRoughCapability>().Mask.TexturePath = "tex/one_mask.dds"),
            ("texture", x => x.GetCapability<MetalRoughCapability>().BaseColour.TexturePath = "tex/roof_base_colour.dds", x => x.GetCapability<MetalRoughCapability>().BaseColour.TexturePath = "tex/plaster_base_colour.dds"),
            ("blood", x => x.GetCapability<BloodCapability>().UseBlood ^= true, x => x.GetCapability<BloodCapability>().UseBlood ^= true),
        ];

        [Test]
        public void AnEditTheSaveWouldWrite_StopsTheBlendUntilItIsUndone([Range(0, 3)] int editIndex)
        {
            var (name, edit, undo) = s_edits[editIndex];
            var node = CreateNode((10, 0, 255));
            Assert.That(IsBlended(node), Is.True);

            edit(node.Material);
            Assert.That(IsBlended(node), Is.False, name);

            undo(node.Material);
            Assert.That(IsBlended(node), Is.True, name);
        }

        [Test]
        public void MakingTheMeshSkinned_StopsTheBlendUntilItIsStaticAgain()
        {
            var node = CreateNode((10, 0, 255));

            node.Geometry.ChangeVertexType(UiVertexFormat.Weighted);
            Assert.That(IsBlended(node), Is.False);

            node.Geometry.ChangeVertexType(UiVertexFormat.Static);
            Assert.That(IsBlended(node), Is.True);
        }
    }
}
