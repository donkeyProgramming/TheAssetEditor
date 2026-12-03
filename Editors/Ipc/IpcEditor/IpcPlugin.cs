using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;

[assembly: AssetEditorPlugin(typeof(Editors.Ipc.IpcPlugin))]

namespace Editors.Ipc
{
    public class IpcPlugin : AssetEditorPlugin
    {
        public override PluginInfo Info => new("ipc", "Open files sent from other programs");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<IExternalPackFileLookup, ExternalPackFileLookup>();
            serviceCollection.AddTransient<IExternalPackLoader, ExternalPackLoader>();
            serviceCollection.AddTransient<IIpcUserNotifier, IpcUserNotifier>();
            serviceCollection.AddTransient<IExternalFileOpenExecutor, ExternalFileOpenExecutor>();
            serviceCollection.AddTransient<IIpcRequestHandler, IpcRequestHandler>();
            serviceCollection.AddSingleton<IUiDispatcher, WpfUiDispatcher>();
            serviceCollection.AddSingleton<AssetEditorIpcServer>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar.AddStartupTask<IpcServerStartupTask>();
        }
    }
}
