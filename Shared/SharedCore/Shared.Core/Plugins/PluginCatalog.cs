using Shared.Core.ToolCreation;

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
        /// <summary>The user installed it, and the online plugin list's maintainers withdrew it, or this version of it,
        /// for example because it's malicious. Its code wasn't loaded.</summary>
        Revoked,
    }

    /// <summary>One plugin the host found, whether or not it loaded.</summary>
    /// <param name="Id">The plugin id, from plugin.json or <see cref="PluginInfo.Id"/>.</param>
    /// <param name="Version">The plugin's own version. A built-in plugin has AssetEditor's.</param>
    /// <param name="BuiltForVersion">The AssetEditor version a plugin in a folder was built against, from its plugin.json; null for built-in ones inside the exe.</param>
    /// <param name="Folder">The folder the plugin was loaded from; null for one bundled inside the exe.</param>
    /// <param name="Message">Why it failed or is disabled; null when it loaded cleanly.</param>
    /// <param name="Warnings">Things that loaded but deserve a look, such as replacing a core service.</param>
    /// <remarks>The init-only properties describe the plugin for Settings > Plugins. Description, author and help page
    /// come from plugin.json (or, for a plugin with none, its assembly's [AssemblyMetadata]), so they're there even when
    /// the plugin's code wasn't loaded. Editors and menu items are what it registered, so only a loaded plugin has them.
    /// </remarks>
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

        /// <summary>What the plugin is for, in English.</summary>
        public string? Description { get; init; }
        public string? Author { get; init; }
        /// <summary>A web address, or the full path of a local file, that documents the plugin.</summary>
        public string? HelpPage { get; init; }
        /// <summary>Ids of the plugins it needs loaded first, from its plugin.json.</summary>
        public IReadOnlyList<string> DependsOn { get; init; } = [];
        /// <summary>The editors it registered. Empty unless it loaded.</summary>
        public IReadOnlyList<EditorInfo> Editors { get; init; } = [];
        /// <summary>The menu bar items it registered. Empty unless it loaded.</summary>
        public IReadOnlyList<MainMenuItemRegistration> MenuItems { get; init; } = [];
        /// <summary>Whether it added a page to Settings > Plugin settings. False unless it loaded.</summary>
        public bool HasSettingsPage { get; init; }
        /// <summary>The assembly of its plugin class. Null unless it loaded.</summary>
        public System.Reflection.Assembly? Assembly { get; init; }
        /// <summary>The side panels it registered. Empty unless it loaded.</summary>
        public IReadOnlyList<PanelRegistration> Panels { get; init; } = [];
    }

    /// <summary>Every plugin the host found at startup, in load order, and what became of it. The host registers it as a
    /// singleton. Enabling or disabling a plugin takes effect on the next start, since nothing unloads.</summary>
    public sealed class PluginCatalog(IReadOnlyList<PluginRecord> plugins)
    {
        public IReadOnlyList<PluginRecord> Plugins { get; } = plugins;
    }
}
