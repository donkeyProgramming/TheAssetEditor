using GameWorld.Core.Rendering.Materials.Capabilities.Metadata;
using GameWorld.Core.Rendering.Materials.Serialization;
using Microsoft.Xna.Framework.Graphics;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Shared.GameFormats.WsModel;

namespace GameWorld.Core.Rendering.Materials.Capabilities
{
    public interface ICapability
    {
        public void Apply(Effect effect, IScopedResourceLibrary resourceLibrary);
        public ICapability Clone();

        void Initialize(WsModelMaterialFile? wsModelMaterial, IRmvMaterial rmvMaterial) { }
        void SerializeToWsModel(WsMaterialTemplateEditor templateHandler) { }
        void SerializeToRmvMaterial(IRmvMaterial rmvMaterial) { }

        /// <summary>Compares the properties marked <see cref="UseForEqualCompareAttribute"/>. Throws if the capabilities are of different types.</summary>
        (bool Result, string Message) AreEqual(ICapability otherCap) => CapabilityComparer.AreEqual(this, otherCap);
    }
}
