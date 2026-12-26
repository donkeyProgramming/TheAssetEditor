using System.Reflection;

namespace GameWorld.Core.Rendering.Materials.Capabilities.Metadata
{
    public enum FieldKind
    {
        Bool,
        Float,
        Vector2,
        Vector4,
        /// <summary>A Vector3 with the components as red, green and blue.</summary>
        Colour,
        Texture,
    }

    /// <summary>One editable value of a capability: a property, or one element of an array property.</summary>
    public sealed class FieldDescriptor(
        PropertyInfo property,
        int? elementIndex,
        FieldKind kind,
        string labelKey,
        string? inlineLabelKey,
        IReadOnlyList<PropertyInfo> enabledWhen)
    {
        public PropertyInfo Property { get; } = property;
        public int? ElementIndex { get; } = elementIndex;
        public FieldKind Kind { get; } = kind;
        public string LabelKey { get; } = labelKey;
        public string? InlineLabelKey { get; } = inlineLabelKey;
        public IReadOnlyList<PropertyInfo> EnabledWhen { get; } = enabledWhen;

        public string Name => ElementIndex == null ? Property.Name : $"{Property.Name}[{ElementIndex}]";

        // The array is read each time, as it can be replaced by the material
        public object GetValue(ICapability capability)
        {
            var value = Property.GetValue(capability)!;
            return ElementIndex == null ? value : ((Array)value).GetValue(ElementIndex.Value)!;
        }

        public void SetValue(ICapability capability, object value)
        {
            if (ElementIndex == null)
                Property.SetValue(capability, value);
            else
                ((Array)Property.GetValue(capability)!).SetValue(value, ElementIndex.Value);
        }

        public bool IsEnabled(ICapability capability)
        {
            if (EnabledWhen.Count == 0)
                return true;
            return EnabledWhen.Any(x => (bool)x.GetValue(capability)!);
        }
    }

    /// <summary>The fields shown on one line, with the label of the first one.</summary>
    public sealed class RowDescriptor(IReadOnlyList<FieldDescriptor> fields)
    {
        public IReadOnlyList<FieldDescriptor> Fields { get; } = fields;
        public FieldDescriptor First => Fields[0];
    }

    public sealed class SectionDescriptor(Type capabilityType, string titleKey, int order, IReadOnlyList<RowDescriptor> rows)
    {
        public Type CapabilityType { get; } = capabilityType;
        public string TitleKey { get; } = titleKey;
        public int Order { get; } = order;
        public IReadOnlyList<RowDescriptor> Rows { get; } = rows;
    }
}
