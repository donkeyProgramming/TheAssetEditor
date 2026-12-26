using GameWorld.Core.Rendering.Materials.Capabilities.Metadata;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using GameWorld.Core.Rendering.Materials.Serialization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Rendering.Materials.Capabilities
{
    [MaterialSection("KitbashTool.Emissive", order: 5)]
    public class EmissiveCapability : ICapability
    {
        // Declared in the order the panel shows them
        [UseForEqualCompare]
        public TextureInput Emissive { get; set; } = new TextureInput(TextureType.Emissive);
        [UseForEqualCompare]
        public TextureInput EmissiveDistortion { get; set; } = new TextureInput(TextureType.EmissiveDistortion);

        [UseForEqualCompare]
        public Vector2 EmissiveDirection { get; set; } = new Vector2(1);

        [UseForEqualCompare]
        [MaterialField("DistortStrength")]
        public float EmissiveDistortStrength { get; set; } = 1;

        [UseForEqualCompare]
        [MaterialField("FresnelStrength")]
        public float EmissiveFresnelStrength { get; set; } = 1;

        [UseForEqualCompare]
        public Vector3 EmissiveTint { get; set; } = new Vector3(1, 0, 0);

        // Colents, where the Alpha is used as time (0-1). RedGreenBlueTime
        [UseForEqualCompare]
        [MaterialField("Gradient{n}")]
        [MaterialRow("Gradient{n}")]
        public Vector3[] GradientColours { get; set; } = [new Vector3(0), new Vector3(0.25f), new Vector3(0.75f), new Vector3(1)];

        [UseForEqualCompare]
        [MaterialRow("Gradient{n}", inlineLabel: "Time")]
        public float[] GradientTimes { get; set; } = [0, 0.33f, 0.66f, 1];

        [UseForEqualCompare]
        [MaterialField("Speed")]
        public float EmissiveSpeed { get; set; } = 1;

        [UseForEqualCompare]
        [MaterialField("PulseSpeed")]
        public float EmissivePulseSpeed { get; set; } = 1;

        [UseForEqualCompare]
        [MaterialField("PulseStrength")]
        public float EmissivePulseStrength { get; set; } = 1;

        [UseForEqualCompare]
        [MaterialField("Strength")]
        public float EmissiveStrength { get; set; } = 1;

        [UseForEqualCompare]
        [MaterialField("Tiling")]
        public Vector2 EmissiveTiling { get; set; } = new Vector2(1);

        public void Apply(Effect effect, IScopedResourceLibrary resourceLibrary)
        {
            Emissive.Apply(effect, resourceLibrary);

            effect.Parameters["CapabilityFlag_ApplyEmissive"].SetValue(true);

            effect.Parameters["Emissive_Tint"].SetValue(EmissiveTint);
            effect.Parameters["Emissive_Strength"].SetValue(EmissiveStrength);
            effect.Parameters["Emissive_Tiling"].SetValue(EmissiveTiling);
            effect.Parameters["Emissive_GradientColours"].SetValue(GradientColours);
            effect.Parameters["Emissive_GradientTimes"].SetValue(GradientTimes);
            effect.Parameters["Emissive_FresnelStrength"].SetValue(EmissiveFresnelStrength);
        }

        public ICapability Clone()
        {
            return new EmissiveCapability()
            {
                Emissive = Emissive.Clone(),
                EmissiveDistortion = EmissiveDistortion.Clone(),
                EmissiveDirection = EmissiveDirection,
                EmissiveDistortStrength = EmissiveDistortStrength,
                EmissiveFresnelStrength = EmissiveFresnelStrength,
                EmissiveSpeed = EmissiveSpeed,
                EmissivePulseSpeed = EmissivePulseSpeed,
                EmissivePulseStrength = EmissivePulseStrength,
                GradientColours = [GradientColours[0], GradientColours[1], GradientColours[2], GradientColours[3]],
                GradientTimes = [GradientTimes[0], GradientTimes[1], GradientTimes[2], GradientTimes[3]],
                EmissiveStrength = EmissiveStrength,
                EmissiveTiling = EmissiveTiling,
                EmissiveTint = EmissiveTint,
            };
        }

        public void Initialize(WsModelMaterialFile? wsModelMaterial, IRmvMaterial rmvMaterial) => EmissiveCapabilitySerializer.Initialize(this, wsModelMaterial, rmvMaterial);
        public void SerializeToWsModel(WsMaterialTemplateEditor templateHandler) => EmissiveCapabilitySerializer.SerializeToWsModel(this, templateHandler);
    }

    public static class EmissiveCapabilitySerializer 
    {
        public static void Initialize(EmissiveCapability output, WsModelMaterialFile? wsModelMaterial, IRmvMaterial rmvMaterial)
        {
            CapabilityHelper.SetTextureFromModel(rmvMaterial, wsModelMaterial, output.Emissive);
            CapabilityHelper.SetTextureFromModel(rmvMaterial, wsModelMaterial, output.EmissiveDistortion);

            output.EmissiveDirection = CapabilityHelper.GetParameterVector2(wsModelMaterial, WsModelParamters.Emissive_Direction, Vector2.One);
            output.EmissiveDistortStrength = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Emissive_DistortStrength, 1);
            output.EmissiveFresnelStrength = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Emissive_FesnelStrength, 1);
            output.EmissivePulseSpeed = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Emissive_PulseSpeed, 1);
            output.EmissivePulseStrength = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Emissive_PulseStrength, 1);
            output.EmissiveSpeed = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Emissive_Speed, 1);
            output.EmissiveStrength = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Emissive_Strength, 1);
            output.EmissiveTint = CapabilityHelper.GetParameterVector3(wsModelMaterial, WsModelParamters.Emissive_Tint, Vector3.Zero);
            output.EmissiveTiling = CapabilityHelper.GetParameterVector2(wsModelMaterial, WsModelParamters.Emissive_Tiling, Vector2.One);

            output.GradientColours[0] = CapabilityHelper.GetParameterVector3(wsModelMaterial, WsModelParamters.Emissive_GradientColour1, Vector3.One);
            output.GradientColours[1] = CapabilityHelper.GetParameterVector3(wsModelMaterial, WsModelParamters.Emissive_GradientColour2, Vector3.One);
            output.GradientColours[2] = CapabilityHelper.GetParameterVector3(wsModelMaterial, WsModelParamters.Emissive_GradientColour3, Vector3.One);
            output.GradientColours[3] = CapabilityHelper.GetParameterVector3(wsModelMaterial, WsModelParamters.Emissive_GradientColour4, Vector3.One);

            output.GradientTimes[0] = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Emissive_GradientTime1, 0);
            output.GradientTimes[1] = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Emissive_GradientTime2, 0);
            output.GradientTimes[2] = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Emissive_GradientTime3, 0);
            output.GradientTimes[3] = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Emissive_GradientTime4, 0);
        }

        public static void SerializeToWsModel(EmissiveCapability typedCap, WsMaterialTemplateEditor templateHandler)
        {
            templateHandler.AddAttribute(WsModelParamters.Texture_Emissive.TemplateName, typedCap.Emissive);
            templateHandler.AddAttribute(WsModelParamters.Texture_EmissiveDistortion.TemplateName, typedCap.EmissiveDistortion);

            templateHandler.AddAttribute(WsModelParamters.Emissive_Direction.TemplateName, typedCap.EmissiveDirection);
            templateHandler.AddAttribute(WsModelParamters.Emissive_DistortStrength.TemplateName, typedCap.EmissiveDistortStrength);
            templateHandler.AddAttribute(WsModelParamters.Emissive_FesnelStrength.TemplateName, typedCap.EmissiveFresnelStrength);
            templateHandler.AddAttribute(WsModelParamters.Emissive_Speed.TemplateName, typedCap.EmissiveSpeed);
            templateHandler.AddAttribute(WsModelParamters.Emissive_PulseSpeed.TemplateName, typedCap.EmissivePulseSpeed);
            templateHandler.AddAttribute(WsModelParamters.Emissive_PulseStrength.TemplateName, typedCap.EmissivePulseStrength);

            templateHandler.AddAttribute(WsModelParamters.Emissive_GradientColour1.TemplateName, typedCap.GradientColours[0]);
            templateHandler.AddAttribute(WsModelParamters.Emissive_GradientColour2.TemplateName, typedCap.GradientColours[1]);
            templateHandler.AddAttribute(WsModelParamters.Emissive_GradientColour3.TemplateName, typedCap.GradientColours[2]);
            templateHandler.AddAttribute(WsModelParamters.Emissive_GradientColour4.TemplateName, typedCap.GradientColours[3]);

            templateHandler.AddAttribute(WsModelParamters.Emissive_GradientTime1.TemplateName, typedCap.GradientTimes[0]);
            templateHandler.AddAttribute(WsModelParamters.Emissive_GradientTime2.TemplateName, typedCap.GradientTimes[1]);
            templateHandler.AddAttribute(WsModelParamters.Emissive_GradientTime3.TemplateName, typedCap.GradientTimes[2]);
            templateHandler.AddAttribute(WsModelParamters.Emissive_GradientTime4.TemplateName, typedCap.GradientTimes[3]);

            templateHandler.AddAttribute(WsModelParamters.Emissive_Strength.TemplateName, typedCap.EmissiveStrength);
            templateHandler.AddAttribute(WsModelParamters.Emissive_Tiling.TemplateName, typedCap.EmissiveTiling);
            templateHandler.AddAttribute(WsModelParamters.Emissive_Tint.TemplateName, typedCap.EmissiveTint);

        }
    }
}
