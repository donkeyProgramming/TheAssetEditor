using System.Collections.Concurrent;
using System.Reflection;
using GameWorld.Core.Rendering.Materials.Capabilities.Utility;
using Microsoft.Xna.Framework;

namespace GameWorld.Core.Rendering.Materials.Capabilities.Metadata
{
    /// <summary>Compares two capabilities of the same type, property by property, for the properties marked with
    /// <see cref="UseForEqualCompareAttribute"/>. Floats and vectors are compared with the tolerance of <see cref="CompareHelper"/>,
    /// textures by path, and arrays element by element.</summary>
    public static class CapabilityComparer
    {
        private static readonly ConcurrentDictionary<Type, IReadOnlyList<PropertyInfo>> _cache = new();

        /// <returns>The first difference found, in the order the properties are declared (base class first).</returns>
        public static (bool Result, string Message) AreEqual(ICapability self, ICapability? other)
        {
            if (other == null || self.GetType() != other.GetType())
                throw new InvalidOperationException($"Comparing {self.GetType()} against {other?.GetType()}");

            foreach (var property in GetComparedProperties(self.GetType()))
            {
                var result = CompareValues(property.GetValue(self), property.GetValue(other), property.Name);
                if (result.Result == false)
                    return result;
            }

            return (true, "");
        }

        /// <summary>The properties <see cref="AreEqual"/> compares for a capability type.</summary>
        public static IReadOnlyList<PropertyInfo> GetComparedProperties(Type capabilityType) => _cache.GetOrAdd(capabilityType, BuildProperties);

        static IReadOnlyList<PropertyInfo> BuildProperties(Type type)
        {
            var properties = CapabilityDescriptorBuilder.GetOrderedProperties(type)
                .Where(x => x.GetCustomAttribute<UseForEqualCompareAttribute>() != null)
                .ToList();

            foreach (var property in properties)
            {
                if (property.GetMethod == null)
                    throw new InvalidOperationException($"{type.Name}.{property.Name} is marked {nameof(UseForEqualCompareAttribute)} but can not be read");
                if (IsSupported(property.PropertyType) == false)
                    throw new NotSupportedException($"{type.Name}.{property.Name} is marked {nameof(UseForEqualCompareAttribute)}, but {property.PropertyType} can not be compared");
            }

            return properties;
        }

        static bool IsSupported(Type type)
        {
            if (type.IsArray)
                return IsSupported(type.GetElementType()!);

            return type == typeof(bool) || type == typeof(int) || type == typeof(float) || type == typeof(string) || type.IsEnum
                || type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Vector4) || type == typeof(TextureInput);
        }

        static (bool Result, string Message) CompareValues(object? self, object? other, string name)
        {
            if (self == null && other == null)
                return (true, "");

            if (self == null || other == null)
                return (false, $"{name} - Different values ({self ?? "null"} vs {other ?? "null"})");

            if (self is Array selfArray && other is Array otherArray)
            {
                if (selfArray.Length != otherArray.Length)
                    return (false, $"{name} - Different lengths ({selfArray.Length} vs {otherArray.Length})");

                for (var i = 0; i < selfArray.Length; i++)
                {
                    var result = CompareValues(selfArray.GetValue(i), otherArray.GetValue(i), $"{name}[{i}]");
                    if (result.Result == false)
                        return result;
                }

                return (true, "");
            }

            var ok = self switch
            {
                bool value => CompareHelper.Compare(value, (bool)other, name, out var result0) ? (true, "") : result0,
                float value => CompareHelper.Compare(value, (float)other, name, out var result1) ? (true, "") : result1,
                Vector2 value => CompareHelper.Compare(value, (Vector2)other, name, out var result2) ? (true, "") : result2,
                Vector3 value => CompareHelper.Compare(value, (Vector3)other, name, out var result3) ? (true, "") : result3,
                Vector4 value => CompareHelper.Compare(value, (Vector4)other, name, out var result4) ? (true, "") : result4,
                TextureInput value => CompareHelper.Compare(value, (TextureInput)other, name, out var result5) ? (true, "") : result5,
                _ => self.Equals(other) ? (true, "") : (false, $"{name} - Different values ({self} vs {other})"),
            };

            return ok;
        }
    }
}
