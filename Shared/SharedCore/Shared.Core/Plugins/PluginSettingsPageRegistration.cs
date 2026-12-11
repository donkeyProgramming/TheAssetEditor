namespace Shared.Core.Plugins
{
    /// <summary>A plugin's page in Settings > Plugin settings, from <see cref="IPluginRegistrar.AddSettings{TSettings, TView}"/>.</summary>
    /// <param name="PluginId">The plugin whose settings section the page edits.</param>
    /// <param name="SettingsType">The plugin's settings class.</param>
    /// <param name="ViewType">The WPF control that shows them, with a copy of the settings as its DataContext.</param>
    public sealed record PluginSettingsPageRegistration(string PluginId, Type SettingsType, Type ViewType);
}
