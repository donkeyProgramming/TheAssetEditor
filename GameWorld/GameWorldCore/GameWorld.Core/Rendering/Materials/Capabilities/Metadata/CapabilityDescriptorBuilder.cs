using System.Collections.Concurrent;
using System.Reflection;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using Microsoft.Xna.Framework;

namespace GameWorld.Core.Rendering.Materials.Capabilities.Metadata
{
    /// <summary>Reads what the material panel shows for a capability from its attributes and the types of its properties.
    /// Properties are taken base class first, then in declaration order.</summary>
    public static class CapabilityDescriptorBuilder
    {
        private static readonly ConcurrentDictionary<Type, SectionDescriptor?> _cache = new();

        /// <returns>Null if the type has no <see cref="MaterialSectionAttribute"/>.</returns>
        public static SectionDescriptor? Build(Type capabilityType) => _cache.GetOrAdd(capabilityType, BuildUncached);

        static SectionDescriptor? BuildUncached(Type type)
        {
            var section = type.GetCustomAttribute<MaterialSectionAttribute>(inherit: false);
            if (section == null)
                return null;

            // Array lengths are the same for every instance
            var defaults = Activator.CreateInstance(type) ?? throw new InvalidOperationException($"Unable to create {type}");

            var rows = new List<List<FieldDescriptor>>();
            var rowIndexByName = new Dictionary<string, int>();

            foreach (var property in GetOrderedProperties(type))
            {
                if (property.GetCustomAttribute<HideInEditorAttribute>() != null)
                    continue;
                if (property.GetMethod == null || property.SetMethod == null || property.GetIndexParameters().Length != 0)
                    continue;

                var isArray = property.PropertyType.IsArray;
                var valueType = isArray ? property.PropertyType.GetElementType()! : property.PropertyType;
                if (TryGetKind(valueType, out var kind) == false)
                    continue;

                var field = property.GetCustomAttribute<MaterialFieldAttribute>();
                var row = property.GetCustomAttribute<MaterialRowAttribute>();
                var enabledWhen = GetEnabledWhen(type, property);
                var count = isArray ? ((Array)property.GetValue(defaults)!).Length : 1;

                for (var i = 0; i < count; i++)
                {
                    var number = (i + 1).ToString();
                    var labelKey = $"{section.KeyPrefix}.{(field?.Label ?? property.Name).Replace("{n}", number)}";
                    var inlineLabelKey = row?.InlineLabel == null ? null : $"{section.KeyPrefix}.{row.InlineLabel.Replace("{n}", number)}";
                    var rowName = row == null ? null : (isArray ? row.Name.Replace("{n}", number) : row.Name);

                    var descriptor = new FieldDescriptor(property, isArray ? i : null, kind, labelKey, inlineLabelKey, enabledWhen);
                    if (rowName != null && rowIndexByName.TryGetValue(rowName, out var rowIndex))
                    {
                        rows[rowIndex].Add(descriptor);
                        continue;
                    }

                    if (rowName != null)
                        rowIndexByName[rowName] = rows.Count;
                    rows.Add([descriptor]);
                }
            }

            return new SectionDescriptor(type, section.TitleKey, section.Order, rows.Select(x => new RowDescriptor(x)).ToList());
        }

        internal static IEnumerable<PropertyInfo> GetOrderedProperties(Type type)
        {
            var hierarchy = new List<Type>();
            for (var current = type; current != null && current != typeof(object); current = current.BaseType)
                hierarchy.Insert(0, current);

            // The metadata token follows the order the properties are declared in
            return hierarchy.SelectMany(x => x
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .OrderBy(p => p.MetadataToken));
        }

        static IReadOnlyList<PropertyInfo> GetEnabledWhen(Type capabilityType, PropertyInfo property)
        {
            var attribute = property.GetCustomAttribute<EnabledWhenAttribute>();
            if (attribute == null)
                return [];

            return attribute.Properties.Select(name =>
            {
                var target = capabilityType.GetProperty(name);
                if (target == null || target.PropertyType != typeof(bool) || target.GetMethod == null)
                    throw new InvalidOperationException($"{capabilityType.Name}.{property.Name} is enabled by '{name}', which is not a readable bool property");
                return target;
            }).ToList();
        }

        static bool TryGetKind(Type type, out FieldKind kind)
        {
            if (type == typeof(bool)) kind = FieldKind.Bool;
            else if (type == typeof(float)) kind = FieldKind.Float;
            else if (type == typeof(Vector2)) kind = FieldKind.Vector2;
            else if (type == typeof(Vector3)) kind = FieldKind.Colour;
            else if (type == typeof(Vector4)) kind = FieldKind.Vector4;
            else if (type == typeof(TextureInput)) kind = FieldKind.Texture;
            else
            {
                kind = default;
                return false;
            }

            return true;
        }
    }
}
