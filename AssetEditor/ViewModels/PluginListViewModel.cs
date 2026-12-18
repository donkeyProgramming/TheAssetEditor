using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Editors;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace AssetEditor.ViewModels
{
    /// <summary>Settings > Plugins > Installed: every plugin the host found at startup, and a checkbox per plugin loaded from a
    /// folder (the user's, a dev build's, or a built-in one shipped in the install's Plugins folder) that turns it off
    /// from the next start. A plugin bundled inside the exe can't be turned off.</summary>
    public partial class PluginListViewModel : ObservableObject
    {
        public ObservableCollection<PluginListItem> Plugins { get; }

        // True once a checkbox differs from how AssetEditor started, so the view can say a restart is needed
        [ObservableProperty] private bool _hasChanges;

        // The plugin the details panel describes
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanRemoveSelected))]
        private PluginListItem? _selectedPlugin;

        private readonly PluginChangesViewModel? _changes;

        /// <summary>Whether the selected plugin is one the user installed, and nothing is waiting to change it.</summary>
        public bool CanRemoveSelected => SelectedPlugin != null && _changes?.CanRemove(SelectedPlugin.Record) == true;

        public PluginListViewModel(PluginCatalog? catalog, ApplicationSettings settings, LocalizationManager localization, PluginChangesViewModel? changes = null)
        {
            _changes = changes;
            if (changes != null)
                changes.Changed += () => OnPropertyChanged(nameof(CanRemoveSelected));

            var records = catalog?.Plugins ?? [];
            var disabled = settings.DisabledPlugins.ToHashSet(StringComparer.Ordinal);
            // As the menu bar has them: an item whose key another has first gets none
            var shortcuts = MainMenuShortcuts.Resolve(records.Where(x => x.Status == PluginStatus.Loaded).SelectMany(x => x.MenuItems));
            KeyGesture? ShortcutOf(MainMenuItemRegistration item) => shortcuts.TryGetValue(item, out var reason) && reason == null ? item.Shortcut : null;
            var items = records
                .Select(x => new PluginListItem(x, PluginListItem.CanBeTurnedOff(x) == false || disabled.Contains(x.Id) == false, localization, OnItemChanged, ShortcutOf));
            Plugins = new ObservableCollection<PluginListItem>(items);

            // Names rather than ids, and the other way round too: turning a plugin off turns off the ones that need it
            string NameOf(string id) => records.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase))?.Name ?? id;
            foreach (var item in Plugins)
            {
                item.DependsOn = PluginListItem.NullIfEmpty(string.Join(", ", item.Record.DependsOn.Select(NameOf)));
                item.NeededBy = PluginListItem.NullIfEmpty(string.Join(", ", records
                    .Where(x => x.DependsOn.Contains(item.Id, StringComparer.OrdinalIgnoreCase))
                    .Select(x => x.Name)
                    .Distinct()));
            }

            _selectedPlugin = Plugins.FirstOrDefault();
        }

        /// <summary>Writes the checkboxes into <see cref="ApplicationSettings.DisabledPlugins"/>. Ids of plugins that
        /// aren't in the list, such as one whose folder is gone for now, stay as they were.</summary>
        public void ApplyTo(ApplicationSettings settings)
        {
            var listed = Plugins.Where(x => x.CanToggle).Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
            var kept = settings.DisabledPlugins.Where(x => listed.Contains(x) == false);
            var disabledNow = Plugins.Where(x => x.CanToggle && x.IsEnabled == false).Select(x => x.Id);
            settings.DisabledPlugins = kept.Concat(disabledNow).Distinct(StringComparer.Ordinal).ToList();
        }

        [RelayCommand]
        private void RemoveSelected()
        {
            if (CanRemoveSelected)
                _changes!.Remove(SelectedPlugin!.Record);
        }

        void OnItemChanged(PluginListItem changed)
        {
            // The setting is per id, so a second folder plugin with the same id follows the first
            foreach (var item in Plugins.Where(x => x != changed && x.CanToggle && x.Id == changed.Id))
                item.IsEnabled = changed.IsEnabled;

            HasChanges = Plugins.Any(x => x.IsEnabled != x.WasEnabled);
        }
    }

    public partial class PluginListItem : ObservableObject
    {
        private readonly Action<PluginListItem> _onChanged;

        public PluginRecord Record { get; }
        public string Id { get; }
        public string Name { get; }
        public string Version { get; }
        public string BuiltForVersion { get; }
        public string Source { get; }
        public string? SourceToolTip { get; }
        public string Status { get; }
        public string? Details { get; }
        public bool CanToggle { get; }
        public bool WasEnabled { get; }

        // The details panel, after Blender's add-on details: description, location, author, version, file, warnings
        public string? Description { get; }
        public string? Author { get; }
        /// <summary>Where the plugin shows up: Editors menu entries and menu bar items, one per line, or a note that it
        /// isn't loaded, so nobody knows. Null if it adds neither. (Null hides a field in the panel.)</summary>
        public string? Location { get; }
        /// <summary>The file types its editors open, with any folder rule.</summary>
        public string? FileTypes { get; }
        /// <summary>Its folder, or a note that it's inside the exe.</summary>
        public string FolderText { get; }
        public string? HelpPage { get; }
        public bool HasFolder => Record.Folder != null;
        public bool HasHelpPage => HelpPage != null;
        /// <summary>The plugins it needs, by name. Set by the list, which knows the others.</summary>
        public string? DependsOn { get; set; }
        /// <summary>The plugins that need it, by name.</summary>
        public string? NeededBy { get; set; }

        [ObservableProperty] private bool _isEnabled;

        /// <param name="shortcutOf">The shortcut a menu item got; by default the one it asked for.</param>
        public PluginListItem(PluginRecord plugin, bool isEnabled, LocalizationManager localization, Action<PluginListItem> onChanged, Func<MainMenuItemRegistration, KeyGesture?>? shortcutOf = null)
        {
            _onChanged = onChanged;
            Record = plugin;
            Id = plugin.Id;
            Name = plugin.Name;
            Version = plugin.Version;
            BuiltForVersion = plugin.BuiltForVersion ?? string.Empty;
            CanToggle = CanBeTurnedOff(plugin);
            Source = plugin.Source == PluginSource.BuiltIn ? localization.Get("SettingsWindow.Plugins.BuiltIn") : ShortFolder(plugin.Folder);
            SourceToolTip = plugin.Folder;
            Status = localization.Get($"SettingsWindow.Plugins.Status.{plugin.Status}");

            var details = new List<string>();
            if (string.IsNullOrWhiteSpace(plugin.Message) == false)
                details.Add(plugin.Message);
            details.AddRange(plugin.Warnings);
            Details = details.Count == 0 ? null : string.Join(Environment.NewLine, details);

            Description = plugin.Description;
            Author = plugin.Author;
            // Only a loaded plugin's registrations are known
            Location = plugin.Status == PluginStatus.Loaded
                ? NullIfEmpty(string.Join(Environment.NewLine, Locations(plugin, localization, shortcutOf ?? (x => x.Shortcut))))
                : localization.Get("SettingsWindow.Plugins.LocationNotLoaded");
            FileTypes = NullIfEmpty(string.Join(Environment.NewLine, plugin.Editors
                .SelectMany(e => e.Extensions.Select(x => e.FolderRules.Count == 0 ? x.Extension : $"{x.Extension} ({string.Join(", ", e.FolderRules)})"))
                .Distinct()));
            FolderText = plugin.Folder ?? localization.Get("SettingsWindow.Plugins.InsideExe");
            HelpPage = plugin.HelpPage != null && (plugin.HelpPage.StartsWith("http", StringComparison.OrdinalIgnoreCase) || File.Exists(plugin.HelpPage)) ? plugin.HelpPage : null;

            WasEnabled = isEnabled;
            _isEnabled = isEnabled;
        }

        // "Editors > Audio > Audio Editor" for each editor in the menu, and "Reports > Search" for each menu bar item, in the
        // menu bar's own words
        static IEnumerable<string> Locations(PluginRecord plugin, LocalizationManager localization, Func<MainMenuItemRegistration, KeyGesture?> shortcutOf)
        {
            string Title(string key, string fallback)
            {
                var text = localization.Get(key);
                return (text == key ? fallback : text).Replace("_", string.Empty);
            }

            var menu = Title("MenuBar.Editors", "Editors");
            foreach (var editor in plugin.Editors.Where(x => x.ShowInEditorsMenu))
            {
                var name = localization.GetEditorName(editor);
                yield return editor.EditorsMenuSection == EditorsMenuSection.Top
                    ? $"{menu} > {name}"
                    : $"{menu} > {Title(EditorsMenuSection.LanguageKey(editor.EditorsMenuSection), editor.EditorsMenuSection)} > {name}";
            }

            foreach (var item in plugin.MenuItems)
            {
                var location = $"{Title(MainMenu.LanguageKey(item.Menu), item.Menu)} > {Title(item.LanguageKey, item.LanguageKey)}";
                yield return shortcutOf(item) is { } shortcut ? $"{location} ({MainMenuShortcuts.Text(shortcut)})" : location;
            }

            // The View menu's checkbox that shows the panel
            foreach (var panel in plugin.Panels)
                yield return $"{Title(MainMenu.LanguageKey(MainMenu.View), MainMenu.View)} > {Title(panel.LanguageKey, panel.LanguageKey)}";

            if (plugin.HasSettingsPage)
                yield return $"{Title("SettingsWindow.Title", "Settings")} > {Title("SettingsWindow.PluginSettings", "Plugin settings")} > {plugin.Name}";
        }

        public static string? NullIfEmpty(string value) => string.IsNullOrEmpty(value) ? null : value;

        [RelayCommand]
        private void OpenFolder()
        {
            if (Record.Folder != null && Directory.Exists(Record.Folder))
                Process.Start("explorer.exe", Record.Folder);
        }

        [RelayCommand]
        private void OpenHelpPage()
        {
            if (HelpPage != null)
                Process.Start(new ProcessStartInfo(HelpPage) { UseShellExecute = true });
        }

        /// <summary>Whether the plugin was loaded from a folder, so the host can skip it at the next start. One
        /// bundled inside the exe has no folder and is always loaded.</summary>
        public static bool CanBeTurnedOff(PluginRecord plugin) => plugin.Folder != null;

        partial void OnIsEnabledChanging(bool value)
        {
            if (CanToggle == false && value != WasEnabled)
                throw new InvalidOperationException($"Plugin '{Id}' is bundled inside AssetEditor and can't be turned off");
        }

        partial void OnIsEnabledChanged(bool value) => _onChanged(this);

        // The last two folders, which tell a Plugins folder from a dev build's, unless the path is that short anyway.
        // The tooltip has the full path.
        static string ShortFolder(string? folder)
        {
            if (string.IsNullOrEmpty(folder))
                return string.Empty;

            var parts = folder.TrimEnd('\\', '/').Split('\\', '/');
            return parts.Length <= 3 ? folder : "…" + Path.DirectorySeparatorChar + string.Join(Path.DirectorySeparatorChar, parts[^2..]);
        }
    }
}
