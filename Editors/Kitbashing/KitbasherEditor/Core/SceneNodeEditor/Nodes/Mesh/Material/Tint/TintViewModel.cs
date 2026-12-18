using CommunityToolkit.Mvvm.ComponentModel;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;
using Shared.Ui.BaseDialogs.ColourPickerButton;
using Shared.Ui.BaseDialogs.MathViews;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Tint
{
    public partial class TintViewModel : MaterialCapabilityViewModel
    {
        private readonly TintCapability _tintCapability;

        [ObservableProperty] bool _applyCapability;

        [ObservableProperty] Vector4ViewModel _tintMask;
        [ObservableProperty] ColourPickerViewModel _tintColour;
        [ObservableProperty] float _tintVariation;

        [ObservableProperty] bool _useFactionColours;
        [ObservableProperty] ColourPickerViewModel _factionColour0;
        [ObservableProperty] ColourPickerViewModel _factionColour1;
        [ObservableProperty] ColourPickerViewModel _factionColour2;
        [ObservableProperty] Vector4ViewModel _factionColour3Mask;

        public TintViewModel(TintCapability tintCapability, IEventHub eventHub, Rmv2MeshNode meshNode)
            : base(eventHub, meshNode)
        {
            _tintCapability = tintCapability;

            _applyCapability = _tintCapability.ApplyCapability;

            _tintMask = new Vector4ViewModel(_tintCapability.DiffuseTintMask, (c) => Edit(() => _tintCapability.DiffuseTintMask = c));
            _tintColour = new ColourPickerViewModel(_tintCapability.DiffuseTintColour, (c) => Edit(() => _tintCapability.DiffuseTintColour = c));
            _tintVariation = _tintCapability.DiffuseTintVariation;

            _useFactionColours = _tintCapability.UseFactionColours;
            _factionColour0 = new ColourPickerViewModel(_tintCapability.FactionColours[0], (c) => Edit(() => _tintCapability.FactionColours[0] = c));
            _factionColour1 = new ColourPickerViewModel(_tintCapability.FactionColours[1], (c) => Edit(() => _tintCapability.FactionColours[1] = c));
            _factionColour2 = new ColourPickerViewModel(_tintCapability.FactionColours[2], (c) => Edit(() => _tintCapability.FactionColours[2] = c));
            _factionColour3Mask = new Vector4ViewModel(_tintCapability.Faction3Mask, (c) => Edit(() => _tintCapability.Faction3Mask = c));
        }

        partial void OnTintVariationChanged(float value) => Edit(() => _tintCapability.DiffuseTintVariation = value);
        partial void OnUseFactionColoursChanged(bool value) => Edit(() => _tintCapability.UseFactionColours = value);
        partial void OnApplyCapabilityChanged(bool value) => Edit(() => _tintCapability.ApplyCapability = value);
    }
}
