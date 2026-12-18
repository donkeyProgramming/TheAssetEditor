using Editors.KitbasherEditor.Services;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.Rendering.Materials;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Microsoft.Xna.Framework;
using Game = Shared.Core.Games.Game;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.RigidModel.Vertex;
using Shared.GameFormats.WsModel;
using Test.TestingUtility.TestUtility;

namespace Test.KitbashEditor.Services
{
    internal class BuildingBlendCombineTests
    {
        // As the scene loader does. The (10, 0, 255) vertices show plaster, the (0, 0, 255) ones stone.
        static Rmv2MeshNode CreateNode((byte Overlay, byte Base, byte Amount) colour, string materialPath = "materials/building.xml.material")
        {
            var wsMaterial = new WsModelMaterialFile("""
                <material>
                 <name>building_array_alpha_off.xml</name>
                 <shader>shaders/rigid_building_blend.xml.shader</shader>
                 <textures>
                  <texture><slot version="2">t_xml_diffuse_base</slot><source>tex/stone_base_colour.dds;tex/plaster_base_colour.dds</source></texture>
                  <texture><slot version="2">t_xml_diffuse_overlay</slot><source>tex/x_base_colour.dds;tex/y_base_colour.dds</source></texture>
                  <texture><slot version="2">t_xml_material_map_base</slot><source>tex/stone_material_map.dds;tex/plaster_material_map.dds</source></texture>
                  <texture><slot version="2">t_xml_normal_base</slot><source>tex/stone_normal.dds;tex/plaster_normal.dds</source></texture>
                 </textures>
                </material>
                """);
            var rmvMaterial = MaterialFactory.Create().CreateMaterial(ModelMaterialEnum.weighted);
            rmvMaterial.SetTexture(TextureType.Diffuse, "tex/none_diffuse.dds");
            var model = new RmvModel
            {
                Material = rmvMaterial,
                Mesh = new RmvMesh { VertexList = [new CommonVertex { Colour = new Vector4(colour.Overlay, colour.Base, colour.Amount, 0) / 255 }] },
            };
            BuildingTextureLayers.PickTextures(wsMaterial, model);
            var material = new CapabilityMaterialFactory(new ApplicationSettingsService(Game.Warhammer3), null!).Create(rmvMaterial, wsMaterial);
            material.RememberLoadedFrom(materialPath, UiVertexFormat.Static);

            var mesh = MeshTestHelper.CreateTriangleMesh();
            mesh.ChangeVertexType(UiVertexFormat.Static);
            return new Rmv2MeshNode(mesh, rmvMaterial, material, null!);
        }

        [Test]
        public void MeshesOfOneMaterial_CombineWhateverTextureIsPickedWhileTheyBlend()
        {
            var plaster = CreateNode((10, 0, 255));
            var stone = CreateNode((0, 0, 255));
            Assert.That(ModelCombiner.HasPotentialCombineMeshes([plaster, stone], out _), Is.True);
            Assert.That(ModelCombiner.HasPotentialCombineMeshes([plaster, CreateNode((10, 0, 255), "materials/other.xml.material")], out _), Is.False);

            // Saved with one texture each from here on, and those differ
            plaster.Material.GetCapability<MetalRoughCapability>().UseAlpha ^= true;
            Assert.That(ModelCombiner.HasPotentialCombineMeshes([plaster, stone], out _), Is.False);
            stone.Material.GetCapability<MetalRoughCapability>().UseAlpha ^= true;
            Assert.That(ModelCombiner.HasPotentialCombineMeshes([plaster, stone], out _), Is.False);
        }
    }
}
