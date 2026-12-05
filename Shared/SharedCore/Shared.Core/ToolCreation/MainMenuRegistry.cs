using Shared.Core.Events;

namespace Shared.Core.ToolCreation
{
    /// <summary>The menu bar's own menus that plugins can add items to. A plugin can also name a menu that isn't
    /// here, which becomes a new menu after Reports, titled MenuBar.&lt;name&gt; (or the name itself if no
    /// language has the key).</summary>
    public static class MainMenu
    {
        /// <summary>Items go after Save, before Settings.</summary>
        public const string File = "File";
        /// <summary>Items go at the end.</summary>
        public const string View = "View";
        /// <summary>Items go at the top, above Touched Files.</summary>
        public const string Reports = "Reports";
        /// <summary>Items go at the end.</summary>
        public const string Help = "Help";

        public static IReadOnlyList<string> Known { get; } = [File, View, Reports, Help];

        /// <summary>The language key that titles a menu.</summary>
        public static string LanguageKey(string menu) => $"MenuBar.{menu}";
    }

    /// <summary>One item a plugin added to the menu bar with <see cref="Plugins.IPluginRegistrar.AddMenuItem"/>.</summary>
    public sealed class MainMenuItemRegistration
    {
        public required string Menu { get; init; }
        /// <summary>Items in one menu keep their registration order; a rule separates each group from the next.</summary>
        public required string Group { get; init; }
        public required string LanguageKey { get; init; }
        public required Type CommandType { get; init; }
        /// <summary>Creates the command through the factory and runs it.</summary>
        public required Action<IUiCommandFactory> Execute { get; init; }
    }

    /// <summary>The items plugins added to the menu bar. Each registration is its own singleton service, so the
    /// registry holds them in the order the plugins registered them.</summary>
    public class MainMenuRegistry(IEnumerable<MainMenuItemRegistration> items)
    {
        private readonly List<MainMenuItemRegistration> _items = items.ToList();

        /// <summary>Every menu that has items, in the order its first item was registered.</summary>
        public IReadOnlyList<string> Menus => _items.Select(x => x.Menu).Distinct().ToList();

        /// <summary>A menu's items, in registration order.</summary>
        public IReadOnlyList<MainMenuItemRegistration> Get(string menu) => _items.Where(x => x.Menu == menu).ToList();
    }
}
