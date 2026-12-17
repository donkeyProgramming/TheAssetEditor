using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.ShaderTexture;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.MetalRough
{
    public partial class MetalRoughViewModel : MaterialCapabilityViewModel
    {
        private readonly MetalRoughCapability _defaultCapability;

        [ObservableProperty] bool _useAlpha;
        
        [ObservableProperty] ShaderTextureViewModel _baseColour;
        [ObservableProperty] ShaderTextureViewModel _materialMap;
        [ObservableProperty] ShaderTextureViewModel _normalMap;
        [ObservableProperty] ShaderTextureViewModel _mask;

        public MetalRoughViewModel(MetalRoughCapability defaultCapability, IUiCommandFactory uiCommandFactory, IPackFileService packFileService, IScopedResourceLibrary resourceLibrary, IPackFileDialogs packFileDialogs, IStandardDialogs standardDialogs, LocalizationManager localizationManager, IEventHub eventHub, Rmv2MeshNode meshNode)
            : base(eventHub, meshNode)
        {
            _defaultCapability = defaultCapability;

            _baseColour = new ShaderTextureViewModel(defaultCapability.BaseColour, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _materialMap = new ShaderTextureViewModel(defaultCapability.MaterialMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _normalMap = new ShaderTextureViewModel(defaultCapability.NormalMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _mask = new ShaderTextureViewModel(defaultCapability.Mask, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);

            _useAlpha = defaultCapability.UseAlpha;
        }

        partial void OnUseAlphaChanged(bool value) => Edit(() => _defaultCapability.UseAlpha = value);
    }
}
