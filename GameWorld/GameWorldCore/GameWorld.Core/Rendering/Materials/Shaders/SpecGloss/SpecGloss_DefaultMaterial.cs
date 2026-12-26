using GameWorld.Core.Rendering.Materials.Capabilities;

namespace GameWorld.Core.Rendering.Materials.Shaders.SpecGloss
{
    public class SpecGloss_DefaultMaterial : CapabilityMaterial
    {
        public SpecGloss_DefaultMaterial(IScopedResourceLibrary resourceLibrary)
            : base(CapabilityMaterialsEnum.SpecGlossPbr_Default, ShaderTypes.Pbr_SpecGloss, resourceLibrary)
        {
            Capabilities =
            [
                new CommonShaderParametersCapability(),
                new SpecGlossCapability(),
                new AnimationCapability(),
                //new TintCapability(),
            ];

            _renderingTechniqueMap[RenderingTechnique.Normal] = "BasicColorDrawing";
            _renderingTechniqueMap[RenderingTechnique.Depth] = "DepthDrawing";
        }

        protected override CapabilityMaterial CreateCloneInstance() => new SpecGloss_DefaultMaterial(_resourceLibrary);
    }
}
