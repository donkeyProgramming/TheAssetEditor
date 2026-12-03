using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.Misc;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace AssetEditor.Services
{
    public class DependencyInjectionConfig
    {
        private readonly DependencyContainer[] _coreContainers;
        private readonly DependencyContainer _hostContainer = new DependencyInjectionContainer();
        private readonly List<EditorInfo> _editors = [];
        private readonly IReadOnlyList<AssetEditorPlugin>? _plugins;

        /// <param name="plugins">The plugins to register, in order. Null registers every built-in plugin.</param>
        public DependencyInjectionConfig(bool loadResources = true, IReadOnlyList<AssetEditorPlugin>? plugins = null)
        {
            _plugins = plugins;
            _coreContainers =
            [
                new Shared.Core.DependencyInjectionContainer(),
                new Shared.Ui.DependencyInjectionContainer(),
                new Shared.GameFormats.DependencyInjectionContainer(),
                new Shared.EmbeddedResources.DependencyInjectionContainer(loadResources),
                new GameWorld.Core.DependencyInjectionContainer(),
            ];
        }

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
            var initialServiceProvider = serviceCollection.BuildServiceProvider(option);

            //Add self and build final provider
            serviceCollection.AddSingleton<IServiceProvider>(initialServiceProvider);
            var serviceProvider = serviceCollection.BuildServiceProvider();

            // Register all tools
            var editorDatabase = serviceProvider.GetRequiredService<IEditorDatabase>();
            foreach (var editor in _editors)
                editorDatabase.Register(editor);
            return serviceProvider;
        }

        private void ConfigureServices(IServiceCollection services, Action<IServiceCollection> replaceServices)
        {
            Logging.Configure(Serilog.Events.LogEventLevel.Information, DirectoryHelper.LogDirectory);

            foreach (var container in _coreContainers)
                container.ConfigureServices(services);

            // The editors, from the list AssetEditor.csproj generates from its project references unless the caller
            // chose the plugins. Loaded after Logging.Configure, so a plugin that fails to load is in the log.
            _editors.Clear();
            foreach (var plugin in _plugins ?? BuiltInPlugins.Load())
            {
                plugin.ConfigureServices(services);
                services.AddSingleton(new LanguageResources(plugin.Info.Id, plugin.GetType().Assembly));

                var registrar = new PluginRegistrar(services, plugin.Info.Id);
                plugin.Register(registrar);
                _editors.AddRange(registrar.Editors);
            }

            _hostContainer.ConfigureServices(services);

            replaceServices?.Invoke(services);
        }
    }
}
