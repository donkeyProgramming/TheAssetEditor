using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace AssetEditor.ViewModels
{
    /// <summary>Settings > Plugins: every plugin the host found at startup, and a checkbox per plugin loaded from a
    /// folder (the user's, a dev build's, or a built-in one shipped in the install's Plugins folder) that turns it off
    /// from the next start. A plugin bundled inside the exe can't be turned off.</summary>
    public partial class PluginListViewModel : ObservableObject
    {
        public ObservableCollection<PluginListItem> Plugins { get; }

        // True once a checkbox differs from how AssetEditor started, so the view can say a restart is needed
        [ObservableProperty] private bool _hasChanges;

        public PluginListViewModel(PluginCatalog? catalog, ApplicationSettings settings, LocalizationManager localization)
        {
            var disabled = settings.DisabledPlugins.ToHashSet(StringComparer.Ordinal);
            var items = (catalog?.Plugins ?? [])
                .Select(x => new PluginListItem(x, PluginListItem.CanBeTurnedOff(x) == false || disabled.Contains(x.Id) == false, localization, OnItemChanged));
            Plugins = new ObservableCollection<PluginListItem>(items);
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

        [ObservableProperty] private bool _isEnabled;

        public PluginListItem(PluginRecord plugin, bool isEnabled, LocalizationManager localization, Action<PluginListItem> onChanged)
        {
            _onChanged = onChanged;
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

            WasEnabled = isEnabled;
            _isEnabled = isEnabled;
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
