using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;

namespace Shared.Core.ToolCreation
{
    /// <summary>Where a tool sits in the Tools menu. Sections are shown in declaration order,
    /// each under a small titled rule except <see cref="Top"/>, which has no title.</summary>
    public enum ToolsMenuSection
    {
        Top,
        Audio,
        Animation,
        Misc,
    }

    public class EditorInfo
    {
        public record ExtensionInfo(string Extension, int Priority);

        public EditorInfo(EditorId id, string displayName, Type view, Type viewModel)
        {
            // default(EditorId) skips EditorId's own check
            if (string.IsNullOrWhiteSpace(id.Value))
                throw new ArgumentException($"{viewModel.Name} was registered without an editor id", nameof(id));

            Id = id;
            DisplayName = displayName;
            View = view;
            ViewModel = viewModel;
        }

        public EditorId Id { get; }

        /// <summary>The English name. MenuBar.Tools.&lt;id&gt; translates it.</summary>
        public string DisplayName { get; }
        public Type View { get; }
        public Type ViewModel { get; }
        public List<ExtensionInfo> Extensions { get; } = [];
        public List<string> FolderRules { get; } = [];
        public bool ShowInToolsMenu { get; set; }
        public ToolsMenuSection ToolsMenuSection { get; set; } = ToolsMenuSection.Misc;
    }

    public static class EditorPriority
    {
        public static int Low => 0;
        public static int Default => 50;
        public static int High => 100;
    }

    /// <summary>Describes an editor that <see cref="Plugins.IPluginRegistrar.AddEditor"/> added.</summary>
    public class EditorInfoBuilder
    {
        private readonly EditorInfo _instance;
        private readonly IServiceCollection _services;

        public EditorInfoBuilder(EditorInfo instance, IServiceCollection services)
        {
            _instance = instance;
            _services = services;
        }

        public EditorInfoBuilder AddToToolsMenu(ToolsMenuSection section = ToolsMenuSection.Misc)
        {
            _instance.ShowInToolsMenu = true;
            _instance.ToolsMenuSection = section;
            return this;
        }

        public EditorInfoBuilder AddExtension(string extension, int priority)
        {
            _instance.Extensions.Add(new EditorInfo.ExtensionInfo(extension.Trim().ToLower(), priority));
            return this;
        }

        public EditorInfoBuilder ValidForFoldersContaining(string filter)
        {
            _instance.FolderRules.Add(filter.Trim().ToLower());
            return this;
        }

        /// <summary>A 3D component only this editor's view gets. It's keyed by the editor's view model type, which
        /// ScopeRepository hands to IScopeOwnerAware services, so other editors' scopes never build it.</summary>
        public EditorInfoBuilder AddGameComponent<TComponent>() where TComponent : class, IGameComponent
        {
            _services.AddScoped<TComponent>();
            _services.AddKeyedScoped<IGameComponent>(_instance.ViewModel, (x, _) => x.GetRequiredService<TComponent>());
            return this;
        }
    }
}
