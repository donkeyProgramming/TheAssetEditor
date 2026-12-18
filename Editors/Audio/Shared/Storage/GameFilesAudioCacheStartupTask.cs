using Microsoft.Extensions.DependencyInjection;
using Shared.Core.PackFiles;
using Shared.Core.Plugins;

namespace Editors.Audio.Shared.Storage
{
    /// <summary>Builds the game-files audio cache if the game packs were loaded at startup. It takes minutes after a
    /// game update, so it runs in the background. Audio editors wait for it or build it on first use.</summary>
    public class GameFilesAudioCacheStartupTask(IPackFileService packFileService, IServiceScopeFactory scopeFactory) : IStartupTask
    {
        private readonly ILogger _logger = Logging.Create<GameFilesAudioCacheStartupTask>();

        public void Run()
        {
            if (packFileService.GetActiveGamePackFileContainers().Any(x => x.IsCaPackFile) == false)
                return;

            _ = Task.Run(() =>
            {
                try
                {
                    // IAudioRepository is scoped; resolving it from the root provider fails when scope validation is on.
                    using var scope = scopeFactory.CreateScope();
                    scope.ServiceProvider.GetRequiredService<IAudioRepository>().EnsureGameFilesCache();
                }
                catch (Exception exception)
                {
                    _logger.Here().Warning($"Failed to build the game-files audio cache: {exception.Message}");
                }
            });
        }
    }
}
