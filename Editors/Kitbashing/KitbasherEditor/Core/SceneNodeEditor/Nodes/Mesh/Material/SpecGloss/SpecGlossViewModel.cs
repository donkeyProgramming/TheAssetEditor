using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.ShaderTexture;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.SpecGloss
{
    public partial class SpecGlossViewModel : MaterialCapabilityViewModel
    {
        private readonly SpecGlossCapability _capability;

        [ObservableProperty] bool _useAlpha;

        [ObservableProperty] ShaderTextureViewModel _specularMap;
        [ObservableProperty] ShaderTextureViewModel _glossMap;
        [ObservableProperty] ShaderTextureViewModel _diffuseMap;
        [ObservableProperty] ShaderTextureViewModel _normalMap;
        [ObservableProperty] ShaderTextureViewModel _mask;

        public SpecGlossViewModel(SpecGlossCapability capability, IUiCommandFactory uiCommandFactory, IPackFileService packFileService, IScopedResourceLibrary resourceLibrary, IPackFileDialogs packFileDialogs, IStandardDialogs standardDialogs, LocalizationManager localizationManager, IEventHub eventHub, Rmv2MeshNode meshNode)
            : base(eventHub, meshNode)
        {
            _capability = capability;

            _specularMap = new ShaderTextureViewModel(capability.SpecularMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _glossMap = new ShaderTextureViewModel(capability.GlossMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _diffuseMap = new ShaderTextureViewModel(capability.DiffuseMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _normalMap = new ShaderTextureViewModel(capability.NormalMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _mask = new ShaderTextureViewModel(capability.Mask, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);

            _useAlpha = _capability.UseAlpha;
        }

        partial void OnUseAlphaChanged(bool value) => Edit(() => _capability.UseAlpha = value);
    }
}
