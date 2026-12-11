using GameWorld.Core.Rendering.Materials.Shaders;
using GameWorld.Core.Services;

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
