using Editors.Audio.AudioExplorer;
using Editors.Audio.Shared.Explorer;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.Audio.AudioExplorerPlugin))]

namespace Editors.Audio
{
    public class AudioExplorerPlugin : AssetEditorPlugin
    {
        public static readonly EditorId AudioExplorerEditor = AudioExplorerRequests.AudioExplorerEditor;

        public override PluginInfo Info => new("audio-explorer", "Audio Explorer");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddScoped<AudioExplorerViewModel>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<AudioExplorerViewModel, AudioExplorerView>(AudioExplorerEditor, "Audio Explorer")
                .AddToToolsMenu(ToolsMenuSection.Audio);
        }
    }
}
