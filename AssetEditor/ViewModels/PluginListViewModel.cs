using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace AssetEditor.ViewModels
{
    /// <summary>Settings > Plugins: every plugin the host found at startup, and a checkbox per folder plugin that turns
    /// it off from the next start. Built-in plugins can't be turned off yet.</summary>
    public partial class PluginListViewModel : ObservableObject
    {
        public ObservableCollection<PluginListItem> Plugins { get; }

        // True once a checkbox differs from how AssetEditor started, so the view can say a restart is needed
        [ObservableProperty] private bool _hasChanges;

        public PluginListViewModel(PluginCatalog? catalog, ApplicationSettings settings, LocalizationManager localization)
        {
            var disabled = settings.DisabledPlugins.ToHashSet(StringComparer.Ordinal);
            var items = (catalog?.Plugins ?? [])
                .Select(x => new PluginListItem(x, x.Source == PluginSource.BuiltIn || disabled.Contains(x.Id) == false, localization, OnItemChanged));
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
            CanToggle = plugin.Source == PluginSource.Folder;
            Source = CanToggle ? ShortFolder(plugin.Folder) : localization.Get("SettingsWindow.Plugins.BuiltIn");
            SourceToolTip = CanToggle ? plugin.Folder : null;
            Status = localization.Get($"SettingsWindow.Plugins.Status.{plugin.Status}");

            var details = new List<string>();
            if (string.IsNullOrWhiteSpace(plugin.Message) == false)
                details.Add(plugin.Message);
            details.AddRange(plugin.Warnings);
            Details = details.Count == 0 ? null : string.Join(Environment.NewLine, details);

            WasEnabled = isEnabled;
            _isEnabled = isEnabled;
        }

        partial void OnIsEnabledChanging(bool value)
        {
            if (CanToggle == false && value != WasEnabled)
                throw new InvalidOperationException($"Built-in plugin '{Id}' can't be turned off");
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
