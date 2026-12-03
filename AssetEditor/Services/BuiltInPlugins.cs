using System.IO;
using System.Reflection;
using Shared.Core.Plugins;

namespace AssetEditor.Services
{
    /// <summary>The plugins bundled with AssetEditor. The GenerateBuiltInPluginList target in AssetEditor.csproj writes
    /// <see cref="AssemblyNames"/> from the host's own project references, and the ones whose assembly carries
    /// [assembly: AssetEditorPlugin] are the built-in plugins.</summary>
    public static partial class BuiltInPlugins
    {
        /// <summary>Creates the built-in plugins, in the order AssetEditor.csproj lists their projects.</summary>
        public static IReadOnlyList<AssetEditorPlugin> Load()
        {
            var plugins = new List<AssetEditorPlugin>();
            foreach (var name in AssemblyNames)
            {
                var plugin = CreatePlugin(LoadAssembly(name));
                if (plugin != null)
                    plugins.Add(plugin);
            }

            return plugins;
        }

        /// <summary>The plugin that an assembly's [assembly: AssetEditorPlugin] names, or null if it has none.</summary>
        public static AssetEditorPlugin? CreatePlugin(Assembly assembly)
        {
            var attribute = assembly.GetCustomAttribute<AssetEditorPluginAttribute>();
            return attribute == null ? null : CreatePlugin(attribute.PluginType, assembly.GetName().Name);
        }

        public static AssetEditorPlugin CreatePlugin(Type pluginType, string? assemblyName)
        {
            if (typeof(AssetEditorPlugin).IsAssignableFrom(pluginType) == false)
                throw new InvalidOperationException($"The [assembly: AssetEditorPlugin] in {assemblyName} names {pluginType.FullName}, which doesn't derive from {nameof(AssetEditorPlugin)}.");
            if (pluginType.IsAbstract || pluginType.GetConstructor(Type.EmptyTypes) == null)
                throw new InvalidOperationException($"The plugin class {pluginType.FullName} in {assemblyName} needs a public parameterless constructor.");

            return (AssetEditorPlugin)Activator.CreateInstance(pluginType)!;
        }

        static Assembly LoadAssembly(string name)
        {
            try
            {
                return Assembly.Load(name);
            }
            catch (FileNotFoundException e)
            {
                throw new InvalidOperationException($"AssetEditor.csproj references {name}, but no assembly of that name loads. The built-in plugin list uses project file names, so the project can't set a different AssemblyName.", e);
            }
        }
    }
}
