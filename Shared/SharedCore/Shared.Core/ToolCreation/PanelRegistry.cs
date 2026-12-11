namespace Shared.Core.ToolCreation
{
    /// <summary>A side panel a plugin added with <see cref="Plugins.IPluginRegistrar.AddPanel"/>. It sits below the pack
    /// tree, and the View menu shows or hides it.</summary>
    public sealed class PanelRegistration
    {
        /// <summary>Unique across all plugins. The user's choice to hide the panel is stored under it.</summary>
        public required string Id { get; init; }
        /// <summary>The panel's title, on its tab and in the View menu.</summary>
        public required string LanguageKey { get; init; }
        /// <summary>Resolved in the main window's scope: one for the whole app, not one per editor tab.</summary>
        public required Type ViewModelType { get; init; }
        /// <summary>Created with its parameterless constructor, with the view model as its DataContext.</summary>
        public required Type ViewType { get; init; }
    }

    /// <summary>The side panels plugins added, in the order the plugins registered them. Each registration is its own
    /// singleton service.</summary>
    public class PanelRegistry(IEnumerable<PanelRegistration> panels)
    {
        public IReadOnlyList<PanelRegistration> Panels { get; } = panels.ToList();
    }
}
