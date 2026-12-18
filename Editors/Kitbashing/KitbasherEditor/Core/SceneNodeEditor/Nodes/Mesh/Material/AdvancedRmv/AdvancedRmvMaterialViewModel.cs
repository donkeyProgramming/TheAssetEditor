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
using static Shared.GameFormats.RigidModel.MaterialHeaders.WeightedMaterial;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.AdvancedRmv
{
    public partial class AdvancedRmvMaterialViewModel : MaterialCapabilityViewModel
    {
        private readonly AdvancedMaterialCapability _capability;

        [ObservableProperty] ShaderTextureViewModel _dirtMap;
        [ObservableProperty] ShaderTextureViewModel _dirtMask;
        [ObservableProperty] ShaderTextureViewModel _decalMask;
        [ObservableProperty] ShaderTextureViewModel _skinMask;

        [ObservableProperty] Vector2ViewModel _uvScale;
        [ObservableProperty] Vector4ViewModel _textureTransform;

        [ObservableProperty] bool _useDecal;
        [ObservableProperty] bool _useDirt;
        [ObservableProperty] bool _useSkin;

        [ObservableProperty] MaterialHintEnum[] _possibleMaterials = [MaterialHintEnum.Decal, MaterialHintEnum.Decal_Dirt, MaterialHintEnum.Skin_Dirt, MaterialHintEnum.Skin, MaterialHintEnum.Dirt];
        [ObservableProperty] MaterialHintEnum _selectedMaterial;

        [ObservableProperty] bool _showDirtMap;
        [ObservableProperty] bool _showDirtMask;
        [ObservableProperty] bool _showDecalMask;
        [ObservableProperty] bool _showSkinMask;
        [ObservableProperty] bool _showUvScale;
        [ObservableProperty] bool _showTextureTransform;
        public AdvancedRmvMaterialViewModel(AdvancedMaterialCapability capability, IUiCommandFactory uiCommandFactory, IPackFileService packFileService, IScopedResourceLibrary resourceLibrary, IPackFileDialogs packFileDialogs, IStandardDialogs standardDialogs, LocalizationManager localizationManager, IEventHub eventHub, Rmv2MeshNode meshNode)
            : base(eventHub, meshNode)
        {
            _capability = capability;

            _useDecal = capability.UseDecal;
            _useDirt = capability.UseDirt;
            _useSkin = capability.UseSkin;

            _dirtMap = new ShaderTextureViewModel(_capability.DirtMap, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _dirtMask = new ShaderTextureViewModel(_capability.DirtMask, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _decalMask = new ShaderTextureViewModel(_capability.DecalMask, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);
            _skinMask = new ShaderTextureViewModel(_capability.SkinMask, packFileService, uiCommandFactory, resourceLibrary, packFileDialogs, standardDialogs, localizationManager, eventHub, meshNode);

            _uvScale = new Vector2ViewModel(_capability.UvScale, OnUvScaleChanged);
            _textureTransform = new Vector4ViewModel(_capability.TextureTransform, OnTextureTransformChanged);

            UpdateVisability();
        }

        void OnUvScaleChanged(Vector2 value) => Edit(() => _capability.UvScale = value);
        void OnTextureTransformChanged(Vector4 value) => Edit(() => _capability.TextureTransform = value);
        partial void OnUseDecalChanged(bool value)
        {
            Edit(() => _capability.UseDecal = value);
            UpdateVisability();
        }

        partial void OnUseDirtChanged(bool value)
        {
            Edit(() => _capability.UseDirt = value);
            UpdateVisability();
        }

        partial void OnUseSkinChanged(bool value)
        {
            Edit(() => _capability.UseSkin = value);
            UpdateVisability();
        }

        void UpdateVisability()
        {
            ShowDirtMap = false;
            ShowDirtMask = false;
            ShowDecalMask = false;
            ShowSkinMask = false;
            ShowUvScale = false;
            ShowTextureTransform = false;

            if (UseDecal)
            {
                ShowTextureTransform = true;
                ShowDecalMask = true;
            }

            if (UseDirt)
            {
                ShowDirtMap = true;
                ShowDirtMask = true;
                ShowUvScale = true;
            }

            if (UseSkin)
            {
                ShowSkinMask = true;
                ShowUvScale = true;
            }
        }

        
    }
}
