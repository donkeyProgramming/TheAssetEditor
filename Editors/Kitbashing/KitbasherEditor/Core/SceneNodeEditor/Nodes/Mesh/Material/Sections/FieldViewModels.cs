using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.ShaderTexture;
using Shared.Ui.BaseDialogs.ColourPickerButton;
using Shared.Ui.BaseDialogs.MathViews;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Sections
{
    /// <summary>One editor on a row of a <see cref="CapabilitySectionViewModel"/>. The view picks the control from the type.</summary>
    public abstract partial class FieldViewModel(string? inlineLabel) : ObservableObject
    {
        /// <summary>Shown in front of the editor, when it shares a row with another one.</summary>
        public string? InlineLabel { get; } = inlineLabel;

        [ObservableProperty] bool _isEnabled = true;
    }

    public partial class BoolFieldViewModel(bool value, string? inlineLabel, Action<bool> onChanged) : FieldViewModel(inlineLabel)
    {
        [ObservableProperty] bool _value = value;

        partial void OnValueChanged(bool value) => onChanged(value);
    }

    public partial class FloatFieldViewModel(float value, string? inlineLabel, Action<float> onChanged) : FieldViewModel(inlineLabel)
    {
        [ObservableProperty] float _value = value;

        public int InputWidth => InlineLabel == null ? 100 : 50;

        partial void OnValueChanged(float value) => onChanged(value);
    }

    public class Vector2FieldViewModel(Vector2ViewModel editor, string? inlineLabel) : FieldViewModel(inlineLabel)
    {
        public Vector2ViewModel Editor { get; } = editor;
    }

    public class Vector4FieldViewModel(Vector4ViewModel editor, string? inlineLabel) : FieldViewModel(inlineLabel)
    {
        public Vector4ViewModel Editor { get; } = editor;
    }

    public class ColourFieldViewModel(ColourPickerViewModel editor, string? inlineLabel) : FieldViewModel(inlineLabel)
    {
        public ColourPickerViewModel Editor { get; } = editor;
    }

    public class TextureFieldViewModel(ShaderTextureViewModel editor, string? inlineLabel) : FieldViewModel(inlineLabel)
    {
        public ShaderTextureViewModel Editor { get; } = editor;
    }

    public partial class FieldRowViewModel(string label, IReadOnlyList<FieldViewModel> fields) : ObservableObject
    {
        public string Label { get; } = label;
        public IReadOnlyList<FieldViewModel> Fields { get; } = fields;

        /// <summary>The label is greyed out when none of the editors on the row are enabled.</summary>
        [ObservableProperty] bool _isEnabled = fields.Any(x => x.IsEnabled);

        public void RefreshEnabled() => IsEnabled = Fields.Any(x => x.IsEnabled);
    }
}
