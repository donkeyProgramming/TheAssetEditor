using CommunityToolkit.Mvvm.ComponentModel;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Materials.Capabilities;
using Editors.KitbasherEditor.ViewModels.SceneNodeEditor.Nodes.MeshNode.Mesh.WsMaterial.ShaderTexture;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;

namespace Editors.KitbasherEditor.ViewModels.SceneNodeEditor.Nodes.MeshNode.Mesh.WsMaterial.SpecGloss
{
    public partial class SpecGlossViewModel : ObservableObject
    {
        private readonly SpecGlossCapability _capability;

        [ObservableProperty] bool _useAlpha;

        [ObservableProperty] ShaderTextureViewModel _specularMap;
        [ObservableProperty] ShaderTextureViewModel _glossMap;
        [ObservableProperty] ShaderTextureViewModel _diffuseMap;
        [ObservableProperty] ShaderTextureViewModel _normalMap;
        [ObservableProperty] ShaderTextureViewModel _mask;

        public SpecGlossViewModel(SpecGlossCapability capability, IUiCommandFactory uiCommandFactory, IPackFileService packFileService, IScopedResourceLibrary resourceLibrary, IPackFileDialogs packFileDialogs, IStandardDialogs standardDialogs, LocalizationManager localizationManager)
        {
            _capability = capability;

            _specularMap = new ShaderTextureViewModel(capability.SpecularMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager);
            _glossMap = new ShaderTextureViewModel(capability.GlossMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager);
            _diffuseMap = new ShaderTextureViewModel(capability.DiffuseMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager);
            _normalMap = new ShaderTextureViewModel(capability.NormalMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager);
            _mask = new ShaderTextureViewModel(capability.Mask, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager);

            _useAlpha = _capability.UseAlpha;
        }

        partial void OnUseAlphaChanged(bool value) => _capability.UseAlpha = value;
    }
}
