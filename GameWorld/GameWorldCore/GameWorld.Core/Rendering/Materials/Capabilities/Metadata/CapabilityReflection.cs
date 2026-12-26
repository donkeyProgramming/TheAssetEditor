using System.Reflection;

namespace GameWorld.Core.Rendering.Materials.Capabilities.Metadata
{
    internal static class CapabilityReflection
    {
        /// <summary>The public instance properties of a capability, base class first and then in the order they are declared in.</summary>
        public static IEnumerable<PropertyInfo> GetOrderedProperties(Type type)
        {
            var hierarchy = new List<Type>();
            for (var current = type; current != null && current != typeof(object); current = current.BaseType)
                hierarchy.Insert(0, current);

            // The metadata token follows the order the properties are declared in
            return hierarchy.SelectMany(x => x
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .OrderBy(p => p.MetadataToken));
        }
    }
}
