using System;
using GameWorld.Core.Rendering.Materials.Capabilities.Metadata;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using GameWorld.Core.Rendering.Materials.Serialization;
using Microsoft.Xna.Framework.Graphics;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Rendering.Materials.Capabilities
{
    public abstract class MaterialBaseCapability : ICapability
    {
        [UseForEqualCompare]
        public bool UseAlpha { get; set; }

        [HideInEditor]
        public float ScaleMult { get; set; } = 1;

        public virtual void Apply(Effect effect, IScopedResourceLibrary resourceLibrary)
        {
            effect.Parameters["UseAlpha"].SetValue(UseAlpha);
        }

        public abstract ICapability Clone();

        public virtual void Initialize(WsModelMaterialFile? wsModelMaterial, IRmvMaterial rmvMaterial) { }

        public virtual void SerializeToWsModel(WsMaterialTemplateEditor templateHandler) { }

        public virtual void SerializeToRmvMaterial(IRmvMaterial rmvMaterial) { }
    }
}
