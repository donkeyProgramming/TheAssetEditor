using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Materials.Shaders;

namespace Test.TestingUtility.TestUtility
{
    public class CapabilityMaterialMock : CapabilityMaterial
    {
        public CapabilityMaterialMock(CapabilityMaterialsEnum materialType) : base(materialType, ShaderTypes.Pbr_SpecGloss, null)
        {

        }
        protected override CapabilityMaterial CreateCloneInstance() => new CapabilityMaterialMock(Type);
    }
}
