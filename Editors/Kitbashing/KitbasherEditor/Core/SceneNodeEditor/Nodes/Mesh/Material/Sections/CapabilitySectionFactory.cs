using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.ShaderTexture;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Capabilities.Metadata;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Sections
{
    public class CapabilitySectionFactory(
        IUiCommandFactory uiCommandFactory,
        IPackFileService packFileService,
        IScopedResourceLibrary resourceLibrary,
        IPackFileDialogs packFileDialogs,
        IStandardDialogs standardDialogs,
        LocalizationManager localizationManager,
        IEventHub eventHub)
    {
        /// <returns>Null if the capability is not editable in the material panel.</returns>
        public CapabilitySectionViewModel? Create(ICapability capability, Rmv2MeshNode meshNode)
        {
            var descriptor = CapabilityDescriptorBuilder.Build(capability.GetType());
            if (descriptor == null)
                return null;

            return new CapabilitySectionViewModel(capability, descriptor, localizationManager, eventHub, meshNode,
                texture => new ShaderTextureViewModel(texture, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode));
        }
    }
}
