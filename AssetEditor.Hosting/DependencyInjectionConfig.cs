using AssetEditor.Hosting.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Commands;
using Shared.Core.DependencyInjection;
using Shared.Core.Misc;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Shared.EmbeddedResources;

namespace AssetEditor.Hosting
{
    public class DependencyInjectionConfig
    {
        private readonly DependencyContainer[] _coreContainers;
        private readonly HostSetup? _host;
        private readonly bool _loadResources;
        private readonly IReadOnlyList<AssetEditorPlugin>? _plugins;
        private readonly IReadOnlyList<string> _pluginSearchPaths;
        private readonly IReadOnlySet<string> _disabledPlugins;
        private readonly string? _builtInPluginsFolder;
        private readonly Func<PluginCandidate, string?>? _revokedReason;
        private readonly string? _pluginsNotLoadedReason;
        private PluginLoader? _loader;

        /// <param name="host">What the program adds. Null boots core and <paramref name="plugins"/> only.</param>
        /// <param name="loadResources">Loads the shared icons and creates the application's folders</param>
        /// <param name="plugins">The built-in plugins to register, in order. Null registers every plugin of
        /// <paramref name="host"/>.</param>
        /// <param name="pluginSearchPaths">Where to look for plugins in folders (see <see cref="PluginDiscovery.Find"/>).
        /// Null or empty loads none; the app passes <see cref="PluginDiscovery.DefaultSearchPaths"/>.</param>
        /// <param name="disabledPlugins">Ids of plugins not to load: folder plugins, and built-in ones from
        /// <paramref name="builtInPluginsFolder"/>.</param>
        /// <param name="builtInPluginsFolder">Where the built-in plugins that aren't inside the exe are, when
        /// <paramref name="plugins"/> is null; the app passes <see cref="PluginDiscovery.BuiltInPluginsFolder"/>. Null
        /// loads them by assembly name instead, which works where they're beside the caller, as in tests.</param>
        /// <param name="revokedReason">Why a plugin in <paramref name="pluginSearchPaths"/> was withdrawn from the online
        /// list, or null if it wasn't. A withdrawn one isn't loaded.</param>
        /// <param name="pluginsNotLoadedReason">Set to load none of the plugins in <paramref name="pluginSearchPaths"/>,
        /// which each say this. The built-in ones still load.</param>
        public DependencyInjectionConfig(HostSetup? host, bool loadResources = true, IReadOnlyList<AssetEditorPlugin>? plugins = null,
            IReadOnlyList<string>? pluginSearchPaths = null, IReadOnlySet<string>? disabledPlugins = null, string? builtInPluginsFolder = null,
            Func<PluginCandidate, string?>? revokedReason = null, string? pluginsNotLoadedReason = null)
        {
            if (host == null && plugins == null)
                throw new ArgumentException($"Without a host there are no built-in plugins to default to, so choose the {nameof(plugins)}.", nameof(plugins));

            _host = host;
            _loadResources = loadResources;
            _plugins = plugins;
            _pluginSearchPaths = pluginSearchPaths ?? [];
            _disabledPlugins = disabledPlugins ?? new HashSet<string>();
            _builtInPluginsFolder = builtInPluginsFolder;
            _revokedReason = revokedReason;
            _pluginsNotLoadedReason = pluginsNotLoadedReason;
            _coreContainers =
            [
                new Shared.Core.DependencyInjectionContainer(),
                new Shared.Ui.DependencyInjectionContainer(),
                new Shared.GameFormats.DependencyInjectionContainer(),
                new GameWorld.Core.DependencyInjectionContainer(),
            ];
        }

        /// <summary>The plugins found by the last <see cref="Build"/>, and what became of each.</summary>
        public PluginCatalog Catalog => _loader?.CreateCatalog() ?? new PluginCatalog([]);

        /// <summary>Builds the services and returns the provider of the main scope (see
        /// <see cref="IScopeRepository.MainScope"/>). Disposing it disposes all of them.</summary>
        /// <param name="forceValidateServiceScopes">Checks that everything registered can be created, and throws when a
        /// scoped service is resolved outside a scope or held by a singleton.</param>
        public IServiceProvider Build(bool forceValidateServiceScopes, Action<IServiceCollection> replaceServices = null)
        {
            var option = new ServiceProviderOptions()
            {
                ValidateOnBuild = forceValidateServiceScopes,
                ValidateScopes = forceValidateServiceScopes,
            };

            // Add all normal classes
            var serviceCollection = new ServiceCollection();
            ConfigureServices(serviceCollection, replaceServices);
            var rootProvider = serviceCollection.BuildServiceProvider(option);
            var serviceProvider = new MainScopeProvider(rootProvider);

            // Register all tools. The loader already turned away any plugin that reused an editor id.
            var editorDatabase = serviceProvider.GetRequiredService<IEditorDatabase>();
            foreach (var editor in _loader!.Editors)
                editorDatabase.Register(editor);
            return serviceProvider;
        }

        // The main scope goes first when disposing, as its services use the singletons
        private sealed class MainScopeProvider(ServiceProvider rootProvider) : IServiceProvider, IDisposable
        {
            private readonly IScopeRepository _scopes = rootProvider.GetRequiredService<IScopeRepository>();

            public object? GetService(Type serviceType) => _scopes.MainScope.GetService(serviceType);

            public void Dispose()
            {
                (_scopes as IDisposable)?.Dispose();
                rootProvider.Dispose();
            }
        }

        private void ConfigureServices(IServiceCollection services, Action<IServiceCollection> replaceServices)
        {
            Logging.Configure(Serilog.Events.LogEventLevel.Information, DirectoryHelper.LogDirectory);

            if (_loadResources)
            {
                IconLibrary.Load();
                DirectoryHelper.EnsureCreated();
            }

            foreach (var container in _coreContainers)
                container.ConfigureServices(services);

            services.AddSingleton<IEditorManager, EditorManager>();
            services.AddTransient<OpenEditorCommand>();
            _host?.Container.ConfigureServices(services);

            // The editors: unless the caller chose the plugins, the built-in ones from the lists AssetEditor.csproj
            // generates, first those inside the exe and then those in the Plugins folder. Then the plugins in other
            // folders. Loaded after Logging.Configure, so a plugin that fails to load is in the log. Each registers on
            // its own: one that fails is rolled back and the rest go on.
            var extensionPoints = _coreContainers.Append(_host?.Container).SelectMany(x => x?.ExtensionPoints ?? []);
            var loader = _loader = new PluginLoader(services, _host?.Version ?? "0.0.0", extensionPoints: extensionPoints);
            if (_plugins != null)
            {
                foreach (var plugin in _plugins)
                    loader.RegisterBuiltIn(plugin);
            }
            else
            {
                RegisterByName(loader, _host!.AssemblyNames);
                loader.TreatRegisteredAsCore();
                if (_builtInPluginsFolder == null)
                {
                    RegisterByName(loader, _host.PluginAssemblyNames);
                }
                else
                {
                    var (found, missing) = PluginDiscovery.FindBuiltIn(_builtInPluginsFolder, _host.PluginAssemblyNames);
                    foreach (var name in missing)
                        loader.RecordBuiltInFailure(name, new InvalidOperationException($"{name} isn't in {_builtInPluginsFolder}. Reinstalling AssetEditor, or building it again, puts it back."));
                    loader.RegisterFolderPlugins(found, _disabledPlugins, PluginSource.BuiltIn);
                }
            }

            if (_pluginSearchPaths.Count != 0)
                loader.RegisterFolderPlugins(PluginDiscovery.Find(_pluginSearchPaths), _disabledPlugins, revokedReason: _revokedReason, notLoadedReason: _pluginsNotLoadedReason);

            services.AddSingleton(loader.CreateCatalog());

            replaceServices?.Invoke(services);
        }

        static void RegisterByName(PluginLoader loader, IEnumerable<string> assemblyNames)
        {
            foreach (var (assemblyName, plugin, error) in PluginActivator.LoadEach(assemblyNames))
            {
                if (plugin != null)
                    loader.RegisterBuiltIn(plugin);
                else
                    loader.RecordBuiltInFailure(assemblyName, error!);
            }
        }
    }
}
