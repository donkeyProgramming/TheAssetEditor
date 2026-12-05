using System.IO;
using System.Reflection;
using Shared.Core.Plugins;

namespace AssetEditor.Services
{
    /// <summary>The plugins built with AssetEditor. The GenerateBuiltInPluginList target in AssetEditor.csproj writes
    /// <see cref="AssemblyNames"/> from the host's own project references, which are inside the exe, and
    /// <see cref="PluginAssemblyNames"/> from its PluginReferences, which AssetEditor loads from its Plugins folder.
    /// The ones whose assembly carries [assembly: AssetEditorPlugin] are the built-in plugins.</summary>
    public static partial class BuiltInPlugins
    {
        /// <summary>Both lists: the assemblies inside the exe, then those in the Plugins folder.</summary>
        public static IReadOnlyList<string> AllAssemblyNames => [.. AssemblyNames, .. PluginAssemblyNames];

        /// <summary>Creates every built-in plugin, in the order AssetEditor.csproj lists their projects, loading each
        /// assembly by name. That finds the ones from the Plugins folder only where they're beside the caller, as in a
        /// test project that references them; AssetEditor itself loads those from its Plugins folder.</summary>
        public static IReadOnlyList<AssetEditorPlugin> Load()
        {
            var plugins = new List<AssetEditorPlugin>();
            foreach (var name in AllAssemblyNames)
            {
                var plugin = CreatePlugin(LoadAssembly(name));
                if (plugin != null)
                    plugins.Add(plugin);
            }

            return plugins;
        }

        /// <summary>The plugin of each assembly in <paramref name="assemblyNames"/>, loaded by name, in order, or why it
        /// couldn't be created. Assemblies without a plugin are left out.</summary>
        public static IReadOnlyList<(string AssemblyName, AssetEditorPlugin? Plugin, Exception? Error)> LoadEach(IEnumerable<string> assemblyNames)
        {
            var results = new List<(string, AssetEditorPlugin?, Exception?)>();
            foreach (var name in assemblyNames)
            {
                try
                {
                    var plugin = CreatePlugin(LoadAssembly(name));
                    if (plugin != null)
                        results.Add((name, plugin, null));
                }
                catch (Exception e)
                {
                    results.Add((name, null, e));
                }
            }

            return results;
        }

        /// <summary>The plugin that an assembly's [assembly: AssetEditorPlugin] names, or null if it has none.</summary>
        public static AssetEditorPlugin? CreatePlugin(Assembly assembly)
        {
            AssetEditorPluginAttribute? attribute;
            try
            {
                attribute = assembly.GetCustomAttribute<AssetEditorPluginAttribute>();
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"Reading the [assembly: AssetEditorPlugin] of {assembly.GetName().Name} failed.", e);
            }

            return attribute == null ? null : CreatePlugin(attribute.PluginType, assembly.GetName().Name);
        }

        public static AssetEditorPlugin CreatePlugin(Type pluginType, string? assemblyName)
        {
            if (typeof(AssetEditorPlugin).IsAssignableFrom(pluginType) == false)
                throw new InvalidOperationException($"The [assembly: AssetEditorPlugin] in {assemblyName} names {pluginType.FullName}, which doesn't derive from {nameof(AssetEditorPlugin)}.");
            if (pluginType.IsAbstract || pluginType.GetConstructor(Type.EmptyTypes) == null)
                throw new InvalidOperationException($"The plugin class {pluginType.FullName} in {assemblyName} needs a public parameterless constructor.");

            try
            {
                return (AssetEditorPlugin)Activator.CreateInstance(pluginType)!;
            }
            catch (TargetInvocationException e)
            {
                throw new InvalidOperationException($"The constructor of the plugin class {pluginType.FullName} in {assemblyName} failed.", e.InnerException ?? e);
            }
        }

        static Assembly LoadAssembly(string name)
        {
            try
            {
                return Assembly.Load(name);
            }
            catch (FileNotFoundException e)
            {
                throw new InvalidOperationException($"AssetEditor.csproj references {name}, but no assembly of that name loads. The built-in plugin list uses project file names, so the project can't set a different AssemblyName, and a PluginReference's assembly only loads by name where it's beside the caller.", e);
            }
        }
    }
}
