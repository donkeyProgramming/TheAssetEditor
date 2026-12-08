using System.Collections.ObjectModel;
using AssetEditor.Services.Plugins;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace AssetEditor.ViewModels
{
    public sealed record PluginChangeItem(string Id, string Text);

    /// <summary>Below both tabs of Settings > Plugins: the installs, updates and removals that wait for a restart, and what
    /// the last start couldn't do. It also knows which plugins there are, and will be after the restart.</summary>
    public partial class PluginChangesViewModel : ObservableObject
    {
        private readonly PluginInstaller _installer;
        private readonly IReadOnlyList<PluginRecord> _plugins;
        private readonly ApplicationSettingsService _settingsService;
        private readonly IStandardDialogs _dialogs;
        private readonly LocalizationManager _localization;
        private IReadOnlyList<PendingPluginChange> _pending = [];

        public ObservableCollection<PluginChangeItem> Items { get; } = [];
        [ObservableProperty] private bool _hasItems;

        /// <summary>What the last start couldn't do, one line each; null if there's nothing.</summary>
        public string? Failures { get; }

        /// <summary>Raised when a change is added or cancelled.</summary>
        public event Action? Changed;

        public PluginChangesViewModel(PluginInstaller installer, PluginCatalog? catalog, ApplicationSettingsService settingsService, IStandardDialogs dialogs, LocalizationManager localization)
        {
            _installer = installer;
            _plugins = catalog?.Plugins ?? [];
            _settingsService = settingsService;
            _dialogs = dialogs;
            _localization = localization;

            Failures = PluginListItem.NullIfEmpty(string.Join(Environment.NewLine, installer.Failures
                .Select(x => Text(x.WillRetry ? "FailedWillRetry" : "Failed", NameOf(x.Id), x.Message))));
            Update();
        }

        static bool IsSame(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        string Text(string key, params object[] arguments) => string.Format(_localization.Get("SettingsWindow.Plugins.Changes." + key), arguments);

        string NameOf(string id) => _plugins.FirstOrDefault(x => IsSame(x.Id, id))?.Name ?? id;

        public PendingPluginChange? FindPending(string id) => _pending.FirstOrDefault(x => IsSame(x.Id, id));

        /// <summary>The plugin with this id that the user installed, which can be updated and removed.</summary>
        public PluginRecord? FindInstalled(string id) => _plugins.FirstOrDefault(x => IsSame(x.Id, id) && CanManage(x));

        /// <summary>The plugin with this id that's built in or a dev build, which can't be.</summary>
        public PluginRecord? FindUnmanaged(string id) => _plugins.FirstOrDefault(x => IsSame(x.Id, id) && CanManage(x) == false);

        bool CanManage(PluginRecord plugin) => plugin.Source == PluginSource.Folder && _installer.Manages(plugin.Folder);

        public bool CanRemove(PluginRecord plugin) => CanManage(plugin) && FindPending(plugin.Id) == null;

        /// <summary>Whether there'll be a plugin with this id after a restart.</summary>
        public bool WillBePresent(string id)
        {
            if (FindUnmanaged(id) != null)
                return true;
            return FindPending(id) is { } pending ? pending.Install != null : FindInstalled(id) != null;
        }

        /// <summary>Removes the plugin at the next start. Asks first only if others need it.</summary>
        public void Remove(PluginRecord plugin)
        {
            var neededBy = _plugins.Where(x => CanManage(x) == false || FindPending(x.Id) == null).Select(x => (x.Name, x.DependsOn))
                .Concat(_pending.Where(x => x.Install != null).Select(x => (x.Install!.Name, x.Install.DependsOn)))
                .Where(x => x.DependsOn.Contains(plugin.Id, StringComparer.OrdinalIgnoreCase))
                .Select(x => x.Name)
                .Distinct()
                .ToList();
            if (neededBy.Count != 0
                && _dialogs.ShowYesNoBox(Text("RemoveNeeded", plugin.Name, string.Join(", ", neededBy)), Text("RemoveTitle", plugin.Name)) != ShowMessageBoxResult.OK)
                return;

            Try(() => _installer.StageRemoval(plugin.Id));
            Update();
        }

        [RelayCommand]
        private void Cancel(PluginChangeItem item)
        {
            Try(() => _installer.Cancel(item.Id));
            Update();
        }

        void Try(Action action)
        {
            try
            {
                action();
            }
            catch (PluginInstallException e)
            {
                _dialogs.ShowDialogBox(e.Message, _localization.Get("SettingsWindow.Plugins"));
            }
        }

        /// <summary>Call this after staging plugins. A plugin that was turned off, removed, and is now installed again is
        /// turned back on.</summary>
        public void OnInstalled()
        {
            Update();

            var disabled = _settingsService.CurrentSettings.DisabledPlugins;
            if (disabled.RemoveAll(id => FindPending(id)?.Install != null && FindInstalled(id) == null && FindUnmanaged(id) == null) != 0)
                _settingsService.Save();
        }

        void Update()
        {
            _pending = _installer.GetPending();
            Items.Clear();
            foreach (var change in _pending)
            {
                var text = change.Install == null ? Text("Remove", NameOf(change.Id))
                    : FindInstalled(change.Id) == null ? Text("Install", change.Install.Name, change.Install.Version)
                    : Text("Update", change.Install.Name, change.Install.Version);
                Items.Add(new PluginChangeItem(change.Id, text));
            }
            HasItems = Items.Count != 0;
            Changed?.Invoke();
        }
    }
}
