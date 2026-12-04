namespace Shared.Core.Plugins
{
    /// <summary>The [AssemblyMetadata] keys Editors/Plugin.props writes from a plugin's csproj, for a plugin loaded
    /// without its plugin.json: the one inside the exe, or one a test chose.</summary>
    public static class PluginMetadataKeys
    {
        public const string Description = "PluginDescription";
        public const string Author = "PluginAuthor";
        public const string HelpPage = "PluginHelpPage";
    }
}
