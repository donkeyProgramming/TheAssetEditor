using Shared.Core.DependencyInjection;

namespace Shared.Core.Plugins
{
    /// <summary>What a plugin adds to AssetEditor. The host calls <see cref="DependencyContainer.ConfigureServices"/>
    /// and then <see cref="Register"/> for each plugin, before it builds the service provider.</summary>
    public abstract class AssetEditorPlugin : DependencyContainer
    {
        public abstract PluginInfo Info { get; }

        /// <summary>Adds the plugin's editors and their file rules.</summary>
        public virtual void Register(IPluginRegistrar registrar) { }
    }

    /// <param name="Id">Unique and stable, because settings will key on it.</param>
    /// <param name="Name">The English name shown in the plugin list.</param>
    public record PluginInfo(string Id, string Name);
}
