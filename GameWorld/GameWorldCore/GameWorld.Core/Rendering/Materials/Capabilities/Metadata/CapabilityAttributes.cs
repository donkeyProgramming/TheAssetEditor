namespace GameWorld.Core.Rendering.Materials.Capabilities.Metadata
{
    /// <summary>Marks a capability as editable in the material panel. <paramref name="keyPrefix"/> is the localisation prefix
    /// of its title (<c>{keyPrefix}.Title</c>) and of the labels of its fields. <paramref name="order"/> sorts the sections.</summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class MaterialSectionAttribute(string keyPrefix, int order) : Attribute
    {
        public string KeyPrefix { get; } = keyPrefix;
        public int Order { get; } = order;
        public string TitleKey => $"{KeyPrefix}.Title";
    }

    /// <summary>Overrides the label of a property. <paramref name="label"/> is a localisation key relative to the section's
    /// prefix, where <c>{n}</c> is replaced by the 1-based element number for array properties. Without it the label key is
    /// <c>{keyPrefix}.{PropertyName}</c>.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class MaterialFieldAttribute(string label) : Attribute
    {
        public string Label { get; } = label;
    }

    /// <summary>Puts the property on a row shared with the other properties that use the same <paramref name="name"/>. The first
    /// one in the class gives the row its label. The others get <paramref name="inlineLabel"/> (a key relative to the section's
    /// prefix) in front of their editor, if any. For an array property, <c>{n}</c> in the name makes one row per element,
    /// otherwise all elements share the row.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class MaterialRowAttribute(string name, string? inlineLabel = null) : Attribute
    {
        public string Name { get; } = name;
        public string? InlineLabel { get; } = inlineLabel;
    }

    /// <summary>The editor is only enabled while at least one of the named bool properties of the capability is true.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class EnabledWhenAttribute(params string[] properties) : Attribute
    {
        public string[] Properties { get; } = properties;
    }

    /// <summary>Keeps a property of a supported type out of the material panel.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class HideInEditorAttribute : Attribute
    {
    }

    /// <summary>The property is part of what <see cref="CapabilityComparer"/> compares when it checks if two capabilities are equal.
    /// Properties without it, such as preview values or what the shader gets from the scene, never make capabilities differ.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class UseForEqualCompareAttribute : Attribute
    {
    }
}
