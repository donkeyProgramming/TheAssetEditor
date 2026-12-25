using GameWorld.Core.Rendering.Materials.Capabilities.Metadata;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using GameWorld.Core.Rendering.Materials.Serialization;
using Microsoft.Xna.Framework.Graphics;
using Shared.Core.Games;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Rendering.Materials.Capabilities
{
    [MaterialSection("KitbashTool.SpecGloss", order: 1)]
    public class SpecGlossCapability : MaterialBaseCapability
    {
        // Declared in the order the panel shows them
        [UseForEqualCompare]
        public TextureInput DiffuseMap { get; set; } = new TextureInput(TextureType.Diffuse);
        [UseForEqualCompare]
        public TextureInput SpecularMap { get; set; } = new TextureInput(TextureType.Specular);
        [UseForEqualCompare]
        public TextureInput GlossMap { get; set; } = new TextureInput(TextureType.Gloss);
        [UseForEqualCompare]
        public TextureInput NormalMap { get; set; } = new TextureInput(TextureType.Normal);
        [UseForEqualCompare]
        public TextureInput Mask { get; set; } = new TextureInput(TextureType.Mask);

        public override void Apply(Effect effect, IScopedResourceLibrary resourceLibrary)
        {
            SpecularMap.Apply(effect, resourceLibrary);
            GlossMap.Apply(effect, resourceLibrary);
            DiffuseMap.Apply(effect, resourceLibrary);
            NormalMap.Apply(effect, resourceLibrary);

            base.Apply(effect, resourceLibrary);    
        }

        public override ICapability Clone()
        {
            return new SpecGlossCapability()
            {
                ScaleMult = ScaleMult,
                UseAlpha = UseAlpha,
                SpecularMap = SpecularMap.Clone(),
                GlossMap = GlossMap.Clone(),
                DiffuseMap = DiffuseMap.Clone(),
                NormalMap = NormalMap.Clone(),
                Mask = Mask.Clone(),
            };
        }

        public override void Initialize(WsModelMaterialFile? wsModelMaterial, IRmvMaterial rmvMaterial)=> SpecGlossCapabilitySerializer.Initialize(this, wsModelMaterial, rmvMaterial);
        public override void SerializeToWsModel(WsMaterialTemplateEditor templateHandler) => SpecGlossCapabilitySerializer.SerializeToWsModel(this, templateHandler);
        public override void SerializeToRmvMaterial(IRmvMaterial rmvMaterial) => SpecGlossCapabilitySerializer.SerializeToRmvMaterial(this, rmvMaterial);
    }

    public static class SpecGlossCapabilitySerializer
    {
        public static void Initialize(SpecGlossCapability output, WsModelMaterialFile? wsModelMaterial, IRmvMaterial rmvMaterial)
        {
            if (wsModelMaterial != null)
            {
                output.UseAlpha = wsModelMaterial.Alpha;
            }
            else
            {
                if (rmvMaterial is WeightedMaterial weightedMaterial == false)
                    throw new Exception($"Unable to convert material of type {rmvMaterial?.MaterialId} into {nameof(WeightedMaterial)}");

                weightedMaterial.IntParams.TryGet(WeightedParamterIds.IntParams_Alpha_index, out var useAlpha);
                output.UseAlpha = useAlpha == 1;
            }

            CapabilityHelper.SetTextureFromModel(rmvMaterial, wsModelMaterial, output.SpecularMap);
            CapabilityHelper.SetTextureFromModel(rmvMaterial, wsModelMaterial, output.GlossMap);
            CapabilityHelper.SetTextureFromModel(rmvMaterial, wsModelMaterial, output.DiffuseMap);
            CapabilityHelper.SetTextureFromModel(rmvMaterial, wsModelMaterial, output.NormalMap);
            CapabilityHelper.SetTextureFromModel(rmvMaterial, wsModelMaterial, output.Mask);

   
        }

        public static void SerializeToWsModel(SpecGlossCapability typedCap, WsMaterialTemplateEditor templateHandler)
        {


            templateHandler.AddAttribute(WsModelParamters.Texture_Specular.TemplateName, typedCap.SpecularMap);
            if (templateHandler.GameHint != Game.Pharaoh)
                templateHandler.AddAttribute(WsModelParamters.Texture_Gloss.TemplateName, typedCap.GlossMap);
            templateHandler.AddAttribute(WsModelParamters.Texture_Diffse.TemplateName, typedCap.DiffuseMap);
            templateHandler.AddAttribute(WsModelParamters.Texture_Normal.TemplateName, typedCap.NormalMap);
            templateHandler.AddAttribute(WsModelParamters.Texture_Mask.TemplateName, typedCap.Mask);
        }

        public static void SerializeToRmvMaterial(SpecGlossCapability typedCap, IRmvMaterial rmvMaterial)
        {
            if (rmvMaterial is not WeightedMaterial weightedMateial)
                throw new Exception($"Input material '{rmvMaterial.GetType()}' is not {nameof(WeightedMaterial)} - Unable to serialize to rmv");
            rmvMaterial.SetTexture(typedCap.SpecularMap.Type, typedCap.SpecularMap.TexturePath);
            rmvMaterial.SetTexture(typedCap.GlossMap.Type, typedCap.GlossMap.TexturePath);
            rmvMaterial.SetTexture(typedCap.DiffuseMap.Type, typedCap.DiffuseMap.TexturePath);
            rmvMaterial.SetTexture(typedCap.NormalMap.Type, typedCap.NormalMap.TexturePath);
            rmvMaterial.SetTexture(typedCap.Mask.Type, typedCap.Mask.TexturePath);

            weightedMateial.IntParams.Set(WeightedParamterIds.IntParams_Alpha_index, typedCap.UseAlpha ? 1 : 0);
        }
    }
}
