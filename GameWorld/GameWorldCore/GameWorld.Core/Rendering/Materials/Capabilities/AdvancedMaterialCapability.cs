using System;
using GameWorld.Core.Rendering.Materials.Capabilities.Metadata;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.RigidModel.Transforms;
using Shared.GameFormats.RigidModel.Types;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Rendering.Materials.Capabilities
{
    [MaterialSection("KitbashTool.AdvancedRmv", order: 2)]
    public class AdvancedMaterialCapability : ICapability
    {
        [UseForEqualCompare]
        public bool UseDirt { get; set; } = true;
        [UseForEqualCompare]
        public bool UseDecal { get; set; } = false;
        [UseForEqualCompare]
        public bool UseSkin { get; set; } = false;

        [UseForEqualCompare]
        [EnabledWhen(nameof(UseDirt))]
        public TextureInput DirtMap { get; set; } = new TextureInput(TextureType.Decal_dirtmap);

        [UseForEqualCompare]
        [EnabledWhen(nameof(UseDirt))]
        public TextureInput DirtMask { get; set; } = new TextureInput(TextureType.Decal_dirtmask);

        [UseForEqualCompare]
        [EnabledWhen(nameof(UseSkin))]
        public TextureInput SkinMask { get; set; } = new TextureInput(TextureType.Skin_mask);

        [UseForEqualCompare]
        [EnabledWhen(nameof(UseDecal))]
        public TextureInput DecalMask { get; set; } = new TextureInput(TextureType.Decal_mask);

        [UseForEqualCompare]
        [EnabledWhen(nameof(UseDirt), nameof(UseSkin))]
        public Vector2 UvScale { get; set; } = new Vector2(1);

        [UseForEqualCompare]
        [EnabledWhen(nameof(UseDecal))]
        public Vector4 TextureTransform { get; set; } = new Vector4(0, 0, 0, 0);

        public void Apply(Effect effect, IScopedResourceLibrary resourceLibrary)
        {

        }

        public ICapability Clone()
        {
            return new AdvancedMaterialCapability()
            {
                DirtMap = DirtMap.Clone(),
                DirtMask = DirtMask.Clone(),
                DecalMask = DecalMask.Clone(),
                SkinMask = SkinMask.Clone(),
                UseDecal = UseDecal,
                UseDirt = UseDirt,
                UseSkin = UseSkin,
                UvScale = UvScale,
                TextureTransform = TextureTransform
            };
        }

        public void Initialize(WsModelMaterialFile? wsModelMaterial, IRmvMaterial rmvMaterial) => AdvancedMaterialCapabilitySerializer.Initialize(this, wsModelMaterial, rmvMaterial);  
        public void SerializeToRmvMaterial(IRmvMaterial rmvMaterial) => AdvancedMaterialCapabilitySerializer.SerializeToRmvMaterial(this, rmvMaterial);
    }


    public static class AdvancedMaterialCapabilitySerializer 
    {
        public static void Initialize(AdvancedMaterialCapability output, WsModelMaterialFile? wsModelMaterial, IRmvMaterial rmvMaterial)
        {
            if (rmvMaterial is not WeightedMaterial weightedMateial)
                throw new Exception($"Input material '{rmvMaterial.GetType()} - {rmvMaterial.MaterialId}' is not {nameof(WeightedMaterial)}, and can not used to create a {nameof(AdvancedMaterialCapability)}");

            CapabilityHelper.SetTextureFromModel(rmvMaterial, null, output.DirtMap);
            CapabilityHelper.SetTextureFromModel(rmvMaterial, null, output.DirtMask);
            CapabilityHelper.SetTextureFromModel(rmvMaterial, null, output.DecalMask);
            CapabilityHelper.SetTextureFromModel(rmvMaterial, null, output.SkinMask);

            output.UseDirt = RmvMaterialUtil.IsDirt(rmvMaterial);
            output.UseDecal = RmvMaterialUtil.IsDecal(rmvMaterial);
            output.UseSkin = RmvMaterialUtil.IsSkin(rmvMaterial);

            if (output.UseDirt)
            {
                var uvScaleX = weightedMateial.FloatParams.Get(WeightedParamterIds.FloatParams_UvScaleX);
                var uvScaleY = weightedMateial.FloatParams.Get(WeightedParamterIds.FloatParams_UvScaleY);
                output.UvScale = new Vector2(uvScaleX, uvScaleY);
            }

            if (output.UseDecal)
                output.TextureTransform = weightedMateial.Vec4Params.Get(WeightedParamterIds.Vec4Params_TextureDecalTransform).ToVector4();
        }

        public static void SerializeToRmvMaterial(AdvancedMaterialCapability typedCap, IRmvMaterial rmvMaterial)
        {
            if (rmvMaterial is not WeightedMaterial weightedMateial)
                throw new Exception($"Input material '{rmvMaterial.GetType()}' is not {nameof(WeightedMaterial)} - Unable to serialize to rmv");

            weightedMateial.MaterialHint = RmvMaterialUtil.GetMaterialHint(typedCap.UseDirt, typedCap.UseDecal, typedCap.UseSkin);
            switch (weightedMateial.MaterialHint)
            {
                case WeightedMaterial.MaterialHintEnum.Dirt:
                    weightedMateial.IntParams.Set(WeightedParamterIds.IntParams_Dirt_index, 1);
                    weightedMateial.IntParams.Set(WeightedParamterIds.IntParams_Decal_index, 1);

                    weightedMateial.FloatParams.Set(WeightedParamterIds.FloatParams_UvScaleX, typedCap.UvScale.X);
                    weightedMateial.FloatParams.Set(WeightedParamterIds.FloatParams_UvScaleY, typedCap.UvScale.Y);

                    rmvMaterial.SetTexture(typedCap.DirtMap.Type, typedCap.DirtMap.TexturePath);
                    rmvMaterial.SetTexture(typedCap.DirtMask.Type, typedCap.DirtMask.TexturePath);
                    break;

                case WeightedMaterial.MaterialHintEnum.Decal_Dirt:
                    weightedMateial.IntParams.Set(WeightedParamterIds.IntParams_Dirt_index, 1);
                    weightedMateial.IntParams.Set(WeightedParamterIds.IntParams_Decal_index, 1);

                    weightedMateial.FloatParams.Set(WeightedParamterIds.FloatParams_UvScaleX, typedCap.UvScale.X);
                    weightedMateial.FloatParams.Set(WeightedParamterIds.FloatParams_UvScaleY, typedCap.UvScale.Y);

                    weightedMateial.Vec4Params.Set(WeightedParamterIds.Vec4Params_TextureDecalTransform, new RmvVector4(typedCap.TextureTransform.X, typedCap.TextureTransform.Y, typedCap.TextureTransform.Z, typedCap.TextureTransform.W));

                    rmvMaterial.SetTexture(typedCap.DirtMap.Type, typedCap.DirtMap.TexturePath);
                    rmvMaterial.SetTexture(typedCap.DirtMask.Type, typedCap.DirtMask.TexturePath);
                    rmvMaterial.SetTexture(typedCap.DecalMask.Type, typedCap.DecalMask.TexturePath);
                    break;

                case WeightedMaterial.MaterialHintEnum.Decal:
                    weightedMateial.Vec4Params.Set(WeightedParamterIds.Vec4Params_TextureDecalTransform, new RmvVector4(typedCap.TextureTransform.X, typedCap.TextureTransform.Y, typedCap.TextureTransform.Z, typedCap.TextureTransform.W));
                    rmvMaterial.SetTexture(typedCap.DecalMask.Type, typedCap.DecalMask.TexturePath);
                    break;

                case WeightedMaterial.MaterialHintEnum.Skin:
                    rmvMaterial.SetTexture(typedCap.SkinMask.Type, typedCap.SkinMask.TexturePath);
                    break;

                case WeightedMaterial.MaterialHintEnum.Skin_Dirt:
                    weightedMateial.IntParams.Set(WeightedParamterIds.IntParams_Dirt_index, 1);
                    weightedMateial.IntParams.Set(WeightedParamterIds.IntParams_Decal_index, 1);

                    weightedMateial.FloatParams.Set(WeightedParamterIds.FloatParams_UvScaleX, typedCap.UvScale.X);
                    weightedMateial.FloatParams.Set(WeightedParamterIds.FloatParams_UvScaleY, typedCap.UvScale.Y);

                    rmvMaterial.SetTexture(typedCap.DirtMap.Type, typedCap.DirtMap.TexturePath);
                    rmvMaterial.SetTexture(typedCap.DirtMask.Type, typedCap.DirtMask.TexturePath);
                    rmvMaterial.SetTexture(typedCap.SkinMask.Type, typedCap.SkinMask.TexturePath);
                    break;
            }
        }
    }
}
