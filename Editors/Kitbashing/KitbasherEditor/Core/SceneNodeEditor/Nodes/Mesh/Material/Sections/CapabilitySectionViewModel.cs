using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.ShaderTexture;
using Editors.KitbasherEditor.Events;
using GameWorld.Core.Rendering.Materials.Capabilities;
using GameWorld.Core.Rendering.Materials.Capabilities.Metadata;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Events;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.ColourPickerButton;
using Shared.Ui.BaseDialogs.MathViews;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Sections
{
    /// <summary>The editor of one capability, built from its <see cref="SectionDescriptor"/>. Every edit is written straight to the capability.</summary>
    public class CapabilitySectionViewModel : ObservableObject
    {
        private readonly ICapability _capability;
        private readonly IEventHub _eventHub;
        private readonly Rmv2MeshNode _meshNode;
        private readonly List<(FieldDescriptor Descriptor, FieldViewModel ViewModel)> _fields = [];

        public string Title { get; }
        public int Order { get; }
        public IReadOnlyList<FieldRowViewModel> Rows { get; }

        public CapabilitySectionViewModel(
            ICapability capability,
            SectionDescriptor descriptor,
            LocalizationManager localizationManager,
            IEventHub eventHub,
            Rmv2MeshNode meshNode,
            Func<TextureInput, ShaderTextureViewModel> createTextureEditor)
        {
            _capability = capability;
            _eventHub = eventHub;
            _meshNode = meshNode;
            Title = GetText(localizationManager, descriptor.TitleKey, descriptor.CapabilityType.Name);
            Order = descriptor.Order;

            var rows = new List<FieldRowViewModel>();
            foreach (var rowDescriptor in descriptor.Rows)
            {
                var fields = new List<FieldViewModel>();
                foreach (var field in rowDescriptor.Fields)
                {
                    var viewModel = CreateField(field, localizationManager, createTextureEditor);
                    fields.Add(viewModel);
                    _fields.Add((field, viewModel));
                }

                var label = GetText(localizationManager, rowDescriptor.First.LabelKey, rowDescriptor.First.Property.Name);
                rows.Add(new FieldRowViewModel(label, fields));
            }

            Rows = rows;
            RefreshEnabled();
        }

        FieldViewModel CreateField(FieldDescriptor field, LocalizationManager localizationManager, Func<TextureInput, ShaderTextureViewModel> createTextureEditor)
        {
            var inlineLabel = field.InlineLabelKey == null ? null : GetText(localizationManager, field.InlineLabelKey, field.InlineLabelKey.Split('.')[^1]);
            var value = field.GetValue(_capability);

            void Set(object newValue)
            {
                Edit(() => field.SetValue(_capability, newValue));
                RefreshEnabled();
            }

            return field.Kind switch
            {
                FieldKind.Bool => new BoolFieldViewModel((bool)value, inlineLabel, x => Set(x)),
                FieldKind.Float => new FloatFieldViewModel((float)value, inlineLabel, x => Set(x)),
                FieldKind.Vector2 => new EditorFieldViewModel(new Vector2ViewModel((Vector2)value, x => Set(x)), inlineLabel),
                FieldKind.Vector4 => new EditorFieldViewModel(new Vector4ViewModel((Vector4)value, x => Set(x)), inlineLabel),
                FieldKind.Colour => new EditorFieldViewModel(new ColourPickerViewModel((Vector3)value, x => Set(x)), inlineLabel),
                FieldKind.Texture => new EditorFieldViewModel(createTextureEditor((TextureInput)value), inlineLabel),
                _ => throw new NotSupportedException($"Unknown field kind {field.Kind}")
            };
        }

        void RefreshEnabled()
        {
            foreach (var (descriptor, viewModel) in _fields)
                viewModel.IsEnabled = descriptor.IsEnabled(_capability);
        }

        // For the settings a save writes, not the ones that only change the preview
        void Edit(Action change)
        {
            change();
            _eventHub.Publish(new KitbashPanelEditedEvent(_meshNode));
        }

        static string GetText(LocalizationManager localizationManager, string key, string fallback)
        {
            var text = localizationManager.Get(key);
            return text == key ? fallback : text;
        }
    }
}
