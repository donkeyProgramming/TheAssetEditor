using System.IO;
using Shared.Core.Misc;

namespace AssetEditor.Hosting.Plugins
{
    /// <summary>The plugins, and versions of plugins, that the online list's maintainers withdrew, such as one found to be
    /// malicious. AssetEditor doesn't load a withdrawn plugin that the user installed, or install one.</summary>
    public sealed class PluginRevocations(IReadOnlyList<ListedPlugin> list)
    {
        public static readonly PluginRevocations None = new([]);

        /// <summary>Why the plugin with this id and version was withdrawn; null if it wasn't.</summary>
        public string? ReasonFor(string id, string? version) =>
            list.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase))?.RevokedReason(version);

        /// <summary>From the list that was saved the last time it was downloaded, since startup can't wait for a new one.
        /// None if there's no saved list, or it can't be read.</summary>
        public static PluginRevocations ReadSaved(string cacheFile)
        {
            try
            {
                if (File.Exists(cacheFile))
                    return new PluginRevocations(PluginList.Parse(File.ReadAllText(cacheFile)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Logging.CreateStatic(typeof(PluginRevocations)).Here().Warning($"Couldn't read the saved plugin list, so no plugin is turned away as withdrawn: {e.Message}");
            }
            return None;
        }
    }
}
