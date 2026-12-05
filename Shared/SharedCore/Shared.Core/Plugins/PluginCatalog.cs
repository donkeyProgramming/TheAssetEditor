namespace Shared.Core.Plugins
{
    public enum PluginSource
    {
        /// <summary>Comes with AssetEditor: either bundled inside the exe (<see cref="PluginRecord.Folder"/> is null, and it
        /// can't be turned off) or shipped in the install's Plugins folder (it can).</summary>
        BuiltIn,
        /// <summary>Loaded from a folder: %USERPROFILE%\AssetEditor\Plugins\&lt;Name&gt;\ or ASSETEDITOR_PLUGIN_PATHS.</summary>
        Folder,
    }

    public enum PluginStatus
    {
        Loaded,
        /// <summary>Turned off in Settings > Plugins, or needs a plugin that's turned off. Its code wasn't loaded.</summary>
        Disabled,
        /// <summary>Loading or registering it threw, or it conflicts with another plugin. Anything it had registered was
        /// rolled back.</summary>
        Failed,
    }

    /// <summary>One plugin the host found, whether or not it loaded.</summary>
    /// <param name="Id">The plugin id, from plugin.json or <see cref="PluginInfo.Id"/>.</param>
    /// <param name="Version">The plugin's own version. A built-in plugin has AssetEditor's.</param>
    /// <param name="BuiltForVersion">The AssetEditor version a plugin in a folder was built against, from its plugin.json; null for built-in ones inside the exe.</param>
    /// <param name="Folder">The folder the plugin was loaded from; null for one bundled inside the exe.</param>
    /// <param name="Message">Why it failed or is disabled; null when it loaded cleanly.</param>
    /// <param name="Warnings">Things that loaded but deserve a look, such as replacing a core service.</param>
    public sealed record PluginRecord(
        string Id,
        string Name,
        string Version,
        string? BuiltForVersion,
        PluginSource Source,
        string? Folder,
        PluginStatus Status,
        string? Message = null,
        IReadOnlyList<string>? Warnings = null)
    {
        public IReadOnlyList<string> Warnings { get; init; } = Warnings ?? [];
    }

    /// <summary>Every plugin the host found at startup, in load order, and what became of it. The host registers it as a
    /// singleton. Enabling or disabling a plugin takes effect on the next start, since nothing unloads.</summary>
    public sealed class PluginCatalog(IReadOnlyList<PluginRecord> plugins)
    {
        public IReadOnlyList<PluginRecord> Plugins { get; } = plugins;
    }
}
