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
    [MaterialSection("KitbashTool.BloodView", order: 3)]
    public class BloodCapability : ICapability
    {
        [UseForEqualCompare]
        [MaterialField("ReceivesBlood")]
        public bool UseBlood { get; set; } = true;

        [UseForEqualCompare]
        [MaterialField("BloodUvScale")]
        public Vector2 UvScale { get; set; } = new Vector2(1);

        [UseForEqualCompare]
        [MaterialField("BloodMapTexture")]
        public TextureInput BloodMask { get; set; } = new TextureInput(TextureType.Blood);

        [HideInEditor]
        public float PreviewBlood { get; set; } = 0;

        public void Apply(Effect effect, IScopedResourceLibrary resourceLibrary)
        {
        }

        public ICapability Clone()
        {
            return new BloodCapability()
            {
                UseBlood = UseBlood,
                BloodMask = BloodMask.Clone(),
                PreviewBlood = PreviewBlood,
                UvScale = UvScale
            };
        }

        public void Initialize(WsModelMaterialFile? wsModelMaterial, IRmvMaterial rmvMaterial) => BloodCapabilitySerialize.Initialize(this, wsModelMaterial, rmvMaterial);
        public void SerializeToWsModel(WsMaterialTemplateEditor templateHandler) => BloodCapabilitySerialize.SerializeToWsModel(this, templateHandler);
    }


    public static class BloodCapabilitySerialize
    {
        public static void Initialize(BloodCapability output, WsModelMaterialFile? wsModelMaterial, IRmvMaterial rmvMaterial)
        {

            CapabilityHelper.SetTextureFromModel(rmvMaterial, wsModelMaterial, output.BloodMask, "commontextures/bloodmap.dds");
            output.UseBlood = CapabilityHelper.GetParameterFloat(wsModelMaterial, WsModelParamters.Blood_Use, 0) == 1;
            output.UvScale = CapabilityHelper.GetParameterVector2(wsModelMaterial, WsModelParamters.Blood_Scale, Vector2.One);
        }

        public static void SerializeToWsModel(BloodCapability typedCap, WsMaterialTemplateEditor templateHandler)
        {
            templateHandler.AddAttribute(WsModelParamters.Texture_Blood.TemplateName, typedCap.BloodMask);
            templateHandler.AddAttribute(WsModelParamters.Blood_Scale.TemplateName, typedCap.UvScale);
            templateHandler.AddAttribute(WsModelParamters.Blood_Use.TemplateName, typedCap.UseBlood);
        }
    }

}
