using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.Plugins;
using Shared.Core.Settings;

namespace AssetEditor.Services
{
    class RecentFilesTracker : IStartupTask, IDisposable
    {
        private readonly IGlobalEventHub _globalEventHub;
        private readonly ApplicationSettingsService _applicationSettingsService;

        public RecentFilesTracker(IGlobalEventHub globalEventHub, ApplicationSettingsService applicationSettingsService) 
        {
            _globalEventHub = globalEventHub;
            _applicationSettingsService = applicationSettingsService;
        }

        public void Run() => _globalEventHub.Register<PackFileContainerAddedEvent>(this, Handler);

        private void Handler(PackFileContainerAddedEvent e)
        {
            if (e.Container.IsCaPackFile)
                return;

            if (string.IsNullOrEmpty(e.Container.SystemFilePath))
                return;

            // A pack being edited is listed by its .pack, not by the project it is edited in
            var path = e.Container.SystemFilePath;
            if (e.Container.ContainerType == PackFileContainerType.SystemFolder && e.Container is SystemFolderContainer project)
                path = project.ProjectFilePath;
            _applicationSettingsService.AddRecentlyOpenedPackFile(path, e.Container.ContainerType, e.Container.IsReadOnly);
            _applicationSettingsService.Save();
        }

        public void Dispose()
        {
            _globalEventHub.UnRegister(this);
        }
    }
}
