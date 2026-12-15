using System.Globalization;
using System.Windows.Input;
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
        /// <summary>Items go at the end, after Undo and Redo.</summary>
        public const string Edit = "Edit";
        /// <summary>Items go at the end.</summary>
        public const string View = "View";
        /// <summary>Items go at the top, above Touched Files.</summary>
        public const string Reports = "Reports";
        /// <summary>Items go at the end.</summary>
        public const string Help = "Help";

        public static IReadOnlyList<string> Known { get; } = [File, Edit, View, Reports, Help];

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
        /// <summary>The key that runs the item from anywhere in the main window, unless the focused control uses the key
        /// itself. Null for none. An item doesn't get its shortcut if core or an item registered before it has the same
        /// one; see <see cref="MainMenuShortcuts.Resolve"/>.</summary>
        public KeyGesture? Shortcut { get; init; }
    }

    /// <summary>Which menu items get the shortcuts they asked for. The first to ask for a key gets it; a key core uses
    /// itself is never given out.</summary>
    public static class MainMenuShortcuts
    {
        /// <summary>The keys the main window handles itself: Ctrl+Shift+F searches the pack tree.</summary>
        public static IReadOnlyList<KeyGesture> Reserved { get; } = [new KeyGesture(Key.F, ModifierKeys.Control | ModifierKeys.Shift)];

        /// <summary>Parses text such as "Ctrl+Shift+H" or "F6". Throws an <see cref="ArgumentException"/> naming the text
        /// if it isn't a key WPF can bind (a letter or digit needs Ctrl or Alt).</summary>
        public static KeyGesture Parse(string shortcut)
        {
            try
            {
                if (new KeyGestureConverter().ConvertFromInvariantString(shortcut) is KeyGesture gesture)
                    return gesture;
            }
            catch (Exception e) when (e is NotSupportedException or ArgumentException or FormatException)
            {
                throw new ArgumentException($"'{shortcut}' isn't a shortcut AssetEditor can use: {e.Message}", nameof(shortcut), e);
            }
            throw new ArgumentException($"'{shortcut}' isn't a shortcut AssetEditor can use", nameof(shortcut));
        }

        /// <summary>The shortcut as the menu shows it, such as "Ctrl+Shift+H".</summary>
        public static string Text(KeyGesture gesture) => gesture.GetDisplayStringForCulture(CultureInfo.InvariantCulture);

        public static bool SameKey(KeyGesture a, KeyGesture b) => a.Key == b.Key && a.Modifiers == b.Modifiers;

        /// <summary>For each item that asked for a shortcut, in registration order, null if it gets it, or why it
        /// doesn't.</summary>
        public static IReadOnlyDictionary<MainMenuItemRegistration, string?> Resolve(IEnumerable<MainMenuItemRegistration> itemsInOrder)
        {
            var output = new Dictionary<MainMenuItemRegistration, string?>(ReferenceEqualityComparer.Instance);
            var taken = new List<MainMenuItemRegistration>();
            foreach (var item in itemsInOrder)
            {
                if (item.Shortcut is not { } gesture || output.ContainsKey(item))
                    continue;

                var text = Text(gesture);
                if (Reserved.Any(x => SameKey(x, gesture)))
                {
                    output[item] = $"The shortcut {text} of the menu item '{item.LanguageKey}' is one AssetEditor uses itself, so the item has no shortcut";
                    continue;
                }

                var owner = taken.FirstOrDefault(x => SameKey(x.Shortcut!, gesture));
                if (owner != null)
                {
                    output[item] = $"The shortcut {text} of the menu item '{item.LanguageKey}' is already the shortcut of '{owner.LanguageKey}', so the item has no shortcut";
                    continue;
                }

                taken.Add(item);
                output[item] = null;
            }
            return output;
        }
    }

    /// <summary>The items plugins added to the menu bar. Each registration is its own singleton service, so the
    /// registry holds them in the order the plugins registered them.</summary>
    public class MainMenuRegistry
    {
        private readonly ILogger _logger = Logging.Create<MainMenuRegistry>();
        private readonly List<MainMenuItemRegistration> _items;
        private readonly IReadOnlyDictionary<MainMenuItemRegistration, string?> _shortcuts;

        public MainMenuRegistry(IEnumerable<MainMenuItemRegistration> items)
        {
            _items = items.ToList();
            _shortcuts = MainMenuShortcuts.Resolve(_items);
            foreach (var reason in _shortcuts.Values.OfType<string>())
                _logger.Here().Warning(reason);
        }

        /// <summary>The shortcut the item has: the one it asked for, or null if it asked for none or another item or
        /// core has it.</summary>
        public KeyGesture? GetShortcut(MainMenuItemRegistration item) =>
            _shortcuts.TryGetValue(item, out var reason) && reason == null ? item.Shortcut : null;

        /// <summary>Every menu that has items, in the order its first item was registered.</summary>
        public IReadOnlyList<string> Menus => _items.Select(x => x.Menu).Distinct().ToList();

        /// <summary>A menu's items, in registration order.</summary>
        public IReadOnlyList<MainMenuItemRegistration> Get(string menu) => _items.Where(x => x.Menu == menu).ToList();
    }
}
