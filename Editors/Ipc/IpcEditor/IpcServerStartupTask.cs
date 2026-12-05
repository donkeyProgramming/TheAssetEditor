using Shared.Core.Plugins;

namespace Editors.Ipc
{
    /// <summary>Starts listening for files sent from other programs. The server is a singleton, so it stops when the
    /// host disposes the service provider on exit.</summary>
    public class IpcServerStartupTask(AssetEditorIpcServer server) : IStartupTask
    {
        public void Run() => server.Start();
    }
}
