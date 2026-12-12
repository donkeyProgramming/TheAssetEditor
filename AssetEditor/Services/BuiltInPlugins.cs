using AssetEditor.Hosting.Plugins;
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
                var plugin = PluginActivator.CreatePlugin(PluginActivator.LoadAssembly(name));
                if (plugin != null)
                    plugins.Add(plugin);
            }

            return plugins;
        }
    }
}
