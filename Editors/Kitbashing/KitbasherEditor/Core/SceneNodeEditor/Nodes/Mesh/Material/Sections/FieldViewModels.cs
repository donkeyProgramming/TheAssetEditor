using CommunityToolkit.Mvvm.ComponentModel;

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

    /// <summary>A field edited by an existing view model (vector, colour or texture). The view picks the control from the type of the <see cref="Editor"/>.</summary>
    public class EditorFieldViewModel(object editor, string? inlineLabel) : FieldViewModel(inlineLabel)
    {
        public object Editor { get; } = editor;
    }

    public class FieldRowViewModel : ObservableObject
    {
        public string Label { get; }
        public IReadOnlyList<FieldViewModel> Fields { get; }

        /// <summary>The label is greyed out when none of the editors on the row are enabled.</summary>
        public bool IsEnabled => Fields.Any(x => x.IsEnabled);

        public FieldRowViewModel(string label, IReadOnlyList<FieldViewModel> fields)
        {
            Label = label;
            Fields = fields;

            foreach (var field in fields)
            {
                field.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(FieldViewModel.IsEnabled))
                        OnPropertyChanged(nameof(IsEnabled));
                };
            }
        }
    }
}
