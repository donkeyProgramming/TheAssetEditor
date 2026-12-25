using GameWorld.Core.Rendering.Materials.Capabilities;
using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering.Materials.Shaders.MetalRough
{
    public class MetalRough_EmissiveMaterial : CapabilityMaterial
    {
        public MetalRough_EmissiveMaterial(IScopedResourceLibrary resourceLibrary)
            : base(CapabilityMaterialsEnum.MetalRoughPbr_Emissive, ShaderTypes.Pbs_MetalRough, resourceLibrary)
        {
            Capabilities =
                [
                    new CommonShaderParametersCapability(),
                    new MetalRoughCapability(),
                    new AnimationCapability(),
                    new BloodCapability(),
                    new EmissiveCapability(),
                    //new TintCapability(),
                ];

            _renderingTechniqueMap[RenderingTechnique.Normal] = "BasicColorDrawing";
            _renderingTechniqueMap[RenderingTechnique.Emissive] = "GlowDrawing";
            _renderingTechniqueMap[RenderingTechnique.Depth] = "DepthDrawing";
        }

        protected override void OnApply(Effect effect)
        {
            // Disable all effects, so they can be enabled later.
            effect.Parameters["CapabilityFlag_ApplyEmissive"].SetValue(false);
            effect.Parameters["CapabilityFlag_ApplyAnimation"].SetValue(false);
            base.OnApply(effect);
        }

        protected override CapabilityMaterial CreateCloneInstance() => new MetalRough_EmissiveMaterial(_resourceLibrary);
    }
}
