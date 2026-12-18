using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.ShaderTexture;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.MathViews;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Blood
{
    public partial class BloodViewModel : MaterialCapabilityViewModel
    {
        private readonly BloodCapability _bloodCapability;

        [ObservableProperty] bool _useBlood;
        [ObservableProperty] ShaderTextureViewModel _bloodMap;
        [ObservableProperty] Vector2ViewModel _bloodUvScale;
        [ObservableProperty] FloatViewModel _bloodPreview;

        public BloodViewModel(BloodCapability bloodCapability, IUiCommandFactory uiCommandFactory, IPackFileService packFileService, IScopedResourceLibrary resourceLibrary, IPackFileDialogs packFileDialogs, IStandardDialogs standardDialogs, LocalizationManager localizationManager, IEventHub eventHub, Rmv2MeshNode meshNode)
            : base(eventHub, meshNode)
        {
            _bloodCapability = bloodCapability;

            _bloodMap = new ShaderTextureViewModel(bloodCapability.BloodMask, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _useBlood = _bloodCapability.UseBlood;
            _bloodUvScale = new Vector2ViewModel(_bloodCapability.UvScale, OnBloodUvScaleChanged);
            _bloodPreview = new FloatViewModel(_bloodCapability.PreviewBlood, OnBloodPreviewChanged);
        }

        void OnBloodUvScaleChanged(Vector2 value) => Edit(() => _bloodCapability.UvScale = value);
        partial void OnUseBloodChanged(bool value) => Edit(() => _bloodCapability.UseBlood = value);
        void OnBloodPreviewChanged(float value) => _bloodCapability.PreviewBlood = value;
    }
}
