using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.Misc;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

namespace AssetEditor.Services
{
    public class DependencyInjectionConfig
    {
        private readonly DependencyContainer[] _coreContainers;
        private readonly AssetEditorPlugin[] _plugins;
        private readonly DependencyContainer _hostContainer = new DependencyInjectionContainer();
        private readonly List<EditorInfo> _editors = [];

        public DependencyInjectionConfig(bool loadResources = true)
        {
            _coreContainers =
            [
                new Shared.Core.DependencyInjectionContainer(),
                new Shared.Ui.DependencyInjectionContainer(),
                new Shared.GameFormats.DependencyInjectionContainer(),
                new Shared.EmbeddedResources.DependencyInjectionContainer(loadResources),
                new GameWorld.Core.DependencyInjectionContainer(),
            ];

            _plugins =
            [
                new Editors.Shared.Core.SharedEditorsPlugin(),
                new Editors.AnimationFragmentEditor.AnimationFragmentEditorPlugin(),
                new Editors.Reports.ReportsPlugin(),
                new Editors.KitbasherEditor.KitbasherPlugin(),
                new Editors.AnimationMeta.AnimationMetaPlugin(),
                new Editors.Audio.AudioPlugin(),
                new Editors.TextureEditor.TextureEditorPlugin(),
                new Editors.AnimationVisualEditors.AnimationVisualEditorsPlugin(),
                new Editors.ImportExport.ImportExportPlugin(),
                new Editor.VisualSkeletonEditor.SkeletonEditorPlugin(),
                new Editors.AnimatioReTarget.AnimationRetargetPlugin(),
                new Editors.Twui.TwuiPlugin(),
                new Editors.Ipc.IpcPlugin(),
                new Editors.BmdEditor.BmdEditorPlugin(),
                new Editors.CscEditor.CscEditorPlugin(),
                new Editors.VfxEditor.VfxEditorPlugin(),
                new Editors.CampaignAnimationSetEditor.CampaignAnimationSetEditorPlugin(),
                new Editors.MusicDatEditor.MusicDatEditorPlugin(),
                new Editors.MusicProjectEditor.MusicProjectEditorPlugin(),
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

            _editors.Clear();
            foreach (var plugin in _plugins)
            {
                plugin.ConfigureServices(services);

                var registrar = new PluginRegistrar(services);
                plugin.Register(registrar);
                _editors.AddRange(registrar.Editors);
            }

            _hostContainer.ConfigureServices(services);

            replaceServices?.Invoke(services);
        }
    }
}
