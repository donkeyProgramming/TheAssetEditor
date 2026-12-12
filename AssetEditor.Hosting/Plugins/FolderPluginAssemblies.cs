using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Shared.Core.Plugins;

namespace AssetEditor.Hosting.Plugins
{
    /// <summary>Loads a folder plugin's entry DLL into the default load context, where it binds to the core assemblies
    /// inside AssetEditor. A custom context would give the plugin its own copies of them, and WPF's XAML loading is
    /// unreliable there. Copies of core DLLs beside a plugin are never used, because the default context finds the
    /// host's first. Anything else the plugin brings (a NuGet package, a native DLL) is found through its
    /// .deps.json, or in its folder.</summary>
    public static class FolderPluginAssemblies
    {
        static readonly object s_lock = new();
        static readonly List<(string Folder, AssemblyDependencyResolver? Resolver)> s_resolvers = [];
        static bool s_hooked;

        /// <summary>Loads the plugin class named by the entry DLL's [assembly: AssetEditorPlugin].</summary>
        /// <exception cref="InvalidOperationException">The DLL is missing, has no plugin, or an assembly of its name is
        /// already loaded.</exception>
        public static AssetEditorPlugin Load(PluginCandidate candidate)
        {
            var manifest = candidate.Manifest ?? throw new InvalidOperationException($"{PluginManifest.FileName} couldn't be read: {candidate.Error}");
            var path = Path.GetFullPath(Path.Combine(candidate.Folder, manifest.EntryAssembly));
            if (File.Exists(path) == false)
                throw new InvalidOperationException($"{PluginManifest.FileName} names {manifest.EntryAssembly} as the plugin's DLL, but it isn't in {candidate.Folder}");

            AssemblyName name;
            try
            {
                name = AssemblyName.GetAssemblyName(path);
            }
            catch (BadImageFormatException e)
            {
                throw new InvalidOperationException($"{manifest.EntryAssembly} isn't a .NET assembly", e);
            }

            // The default context holds one assembly per name, so a second one would silently be the first
            var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => string.Equals(x.GetName().Name, name.Name, StringComparison.OrdinalIgnoreCase));
            if (loaded != null)
            {
                var where = string.IsNullOrEmpty(loaded.Location) ? "inside AssetEditor" : loaded.Location;
                throw new InvalidOperationException($"An assembly named {name.Name} is already loaded ({where}), so this plugin's {manifest.EntryAssembly} can't be. Two plugins can't share a DLL name, and a plugin can't be a copy of a built-in one.");
            }

            AddResolver(candidate.Folder, path);
            var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            return PluginActivator.CreatePlugin(assembly)
                ?? throw new InvalidOperationException($"{manifest.EntryAssembly} has no [assembly: AssetEditorPlugin], so it isn't a plugin");
        }

        static void AddResolver(string folder, string entryPath)
        {
            lock (s_lock)
            {
                AssemblyDependencyResolver? resolver = null;
                try
                {
                    resolver = new AssemblyDependencyResolver(entryPath);
                }
                catch (InvalidOperationException e)
                {
                    // Without a usable .deps.json, dependencies are only looked for beside the DLL
                    Logging.CreateStatic(typeof(FolderPluginAssemblies)).Here().Warning($"No dependency resolver for {entryPath}: {e.Message}");
                }

                s_resolvers.Add((Path.GetFullPath(folder), resolver));
                if (s_hooked)
                    return;

                AssemblyLoadContext.Default.Resolving += ResolveAssembly;
                AssemblyLoadContext.Default.ResolvingUnmanagedDll += ResolveUnmanagedDll;
                s_hooked = true;
            }
        }

        // Only called for names the default context didn't find: the host's own assemblies always win
        static Assembly? ResolveAssembly(AssemblyLoadContext context, AssemblyName name)
        {
            foreach (var (folder, resolver) in ResolversFor(null))
            {
                var path = resolver?.ResolveAssemblyToPath(name) ?? Path.Combine(folder, name.Name + ".dll");
                if (File.Exists(path))
                    return context.LoadFromAssemblyPath(path);
            }

            return null;
        }

        static IntPtr ResolveUnmanagedDll(Assembly requestingAssembly, string name)
        {
            foreach (var (_, resolver) in ResolversFor(requestingAssembly))
            {
                var path = resolver?.ResolveUnmanagedDllToPath(name);
                if (path != null && File.Exists(path))
                    return NativeLibrary.Load(path);
            }

            return IntPtr.Zero;
        }

        // The requesting assembly's own plugin first, then the others
        static List<(string Folder, AssemblyDependencyResolver? Resolver)> ResolversFor(Assembly? requestingAssembly)
        {
            lock (s_lock)
            {
                var location = requestingAssembly?.Location;
                if (string.IsNullOrEmpty(location))
                    return [.. s_resolvers];

                return s_resolvers
                    .OrderBy(x => location.StartsWith(x.Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ToList();
            }
        }
    }
}
