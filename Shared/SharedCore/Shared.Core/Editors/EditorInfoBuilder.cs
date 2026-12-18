using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xna.Framework;

namespace Shared.Core.Editors
{
    /// <summary>The Editors menu sections AssetEditor knows. A section is a string, so a plugin can add its own:
    /// known sections come first, in the order below, then any others by name. Each has a small titled rule
    /// (MenuBar.Editors.Section.&lt;name&gt;, or the name itself if no language has the key) except
    /// <see cref="Top"/>, which has no title.</summary>
    public static class EditorsMenuSection
    {
        public const string Top = "Top";
        public const string Audio = "Audio";
        public const string Animation = "Animation";
        public const string Misc = "Misc";

        private static readonly string[] s_knownOrder = [Top, Audio, Animation, Misc];

        /// <summary>Sorts sections: the known ones in their fixed order, then the rest by ordinal name.</summary>
        public static IComparer<string> Comparer { get; } = Comparer<string>.Create((a, b) =>
        {
            var indexA = Array.IndexOf(s_knownOrder, a);
            var indexB = Array.IndexOf(s_knownOrder, b);
            if (indexA >= 0 && indexB >= 0)
                return indexA.CompareTo(indexB);
            if (indexA >= 0)
                return -1;
            if (indexB >= 0)
                return 1;
            return string.CompareOrdinal(a, b);
        });

        /// <summary>The language key that titles a section.</summary>
        public static string LanguageKey(string section) => $"MenuBar.Editors.Section.{section}";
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

        /// <summary>The English name. MenuBar.Editors.&lt;id&gt; translates it.</summary>
        public string DisplayName { get; }
        public Type View { get; }
        public Type ViewModel { get; }
        public List<ExtensionInfo> Extensions { get; } = [];
        public List<string> FolderRules { get; } = [];
        public bool ShowInEditorsMenu { get; set; }
        public string EditorsMenuSection { get; set; } = Editors.EditorsMenuSection.Misc;
    }

    /// <summary>When several editors can open a file, the user picks one. The priority orders that list, highest first,
    /// and the first is selected when it opens; it never picks an editor by itself.</summary>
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

        /// <param name="section">One of <see cref="EditorsMenuSection"/>'s constants, or a new section's name.</param>
        public EditorInfoBuilder AddToEditorsMenu(string section = EditorsMenuSection.Misc)
        {
            if (string.IsNullOrWhiteSpace(section))
                throw new ArgumentException($"{_instance.Id} was added to the Editors menu without a section", nameof(section));

            _instance.ShowInEditorsMenu = true;
            _instance.EditorsMenuSection = section;
            return this;
        }

        public EditorInfoBuilder AddExtension(string extension, int priority)
        {
            _instance.Extensions.Add(new EditorInfo.ExtensionInfo(extension.Trim().ToLower(), priority));
            return this;
        }

        /// <summary>Only offers the editor for files whose path, with "\" between folders and the file's name included,
        /// contains this text. Write a whole folder name as "\name\", or it also matches part of a longer one. With
        /// several rules, one has to match.</summary>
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
