using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using AssetEditor.Hosting.Plugins;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Shared.Core.Plugins;
using Shared.Core.Services;

namespace AssetEditor.ViewModels
{
    /// <summary>Settings > Plugins > Browse: the plugins in the online list, which can be installed, updated and removed
    /// here. The list is downloaded when the tab is first opened, not when AssetEditor starts.</summary>
    public partial class PluginBrowserViewModel : ObservableObject
    {
        private readonly PluginListService _listService;
        private readonly PluginInstaller _installer;
        private readonly PluginChangesViewModel _changes;
        private readonly IStandardDialogs _dialogs;
        private readonly LocalizationManager _localization;
        private readonly Version _assetEditorVersion;
        // The plugins on offer: not withdrawn, and with a release
        private IReadOnlyList<ListedPlugin> _list = [];
        // The whole list, the withdrawn plugins included
        private IReadOnlyList<ListedPlugin> _all = [];
        private bool _wasOpened;

        /// <summary>The plugins that match <see cref="SearchText"/>.</summary>
        public ObservableCollection<PluginBrowserItem> Plugins { get; } = [];

        [ObservableProperty] private PluginBrowserItem? _selectedPlugin;
        [ObservableProperty] private string _searchText = string.Empty;
        // Whether the tab is showing. The view sets it.
        [ObservableProperty] private bool _isOpen;
        // What it's doing, what went wrong, or why the list is empty
        [ObservableProperty] private string? _message;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RefreshCommand), nameof(InstallCommand), nameof(InstallFromFileCommand))]
        private bool _isBusy;

        private bool IsIdle => IsBusy == false;

        public PluginBrowserViewModel(PluginListService listService, PluginInstaller installer, PluginChangesViewModel changes, IStandardDialogs dialogs, LocalizationManager localization, Version assetEditorVersion)
        {
            _listService = listService;
            _installer = installer;
            _changes = changes;
            _dialogs = dialogs;
            _localization = localization;
            _assetEditorVersion = assetEditorVersion;
            _changes.Changed += ShowPlugins;
        }

        string Text(string key, params object[] arguments) => string.Format(_localization.Get("SettingsWindow.Plugins.Browse." + key), arguments);

        partial void OnIsOpenChanged(bool value)
        {
            if (value == false || _wasOpened)
                return;
            _wasOpened = true;
            RefreshCommand.Execute(null);
        }

        partial void OnSearchTextChanged(string value) => ShowPlugins();

        // A change makes new items, so the selection moves to the new item of the same plugin
        void ShowPlugins()
        {
            var selected = SelectedPlugin?.Plugin.Id;
            var words = SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Plugins.Clear();
            foreach (var plugin in _list)
            {
                var text = string.Join(' ', plugin.Id, plugin.Name, plugin.Author, plugin.Description);
                if (words.All(x => text.Contains(x, StringComparison.CurrentCultureIgnoreCase)))
                    Plugins.Add(new PluginBrowserItem(plugin, NamesOf(plugin), _changes, _assetEditorVersion, Text));
            }
            SelectedPlugin = Plugins.FirstOrDefault(x => x.Plugin.Id == selected) ?? Plugins.FirstOrDefault();
        }

        string? NamesOf(ListedPlugin plugin) => PluginListItem.NullIfEmpty(string.Join(", ",
            (plugin.ChooseRelease(_assetEditorVersion) ?? plugin.Releases[0]).DependsOn.Select(NameOf)));

        string NameOf(string id) =>
            _all.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase))?.Name
            ?? (_changes.FindUnmanaged(id) ?? _changes.FindInstalled(id))?.Name
            ?? id;

        [RelayCommand(CanExecute = nameof(IsIdle))]
        private async Task Refresh()
        {
            IsBusy = true;
            Message = Text("Loading");
            try
            {
                var result = await _listService.GetListAsync();
                _all = result.Plugins;
                _list = result.Plugins.Where(x => x.Revoked == null && x.Releases.Count != 0).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                ShowPlugins();
                Message = result switch
                {
                    { Error: not null, SavedAt: { } savedAt } => Text("Offline", savedAt.ToString("d"), result.Error),
                    { Error: not null } => Text("LoadFailed", result.Error),
                    { Plugins.Count: 0 } => Text("Empty"),
                    _ => null,
                };
            }
            finally
            {
                IsBusy = false;
            }
        }

        [RelayCommand(CanExecute = nameof(IsIdle))]
        private Task Install(PluginBrowserItem item) => InstallAsync(item.Plugin.Name, async () =>
        {
            var downloads = PluginListService.FindDownloads(item.Plugin, _all, _changes.WillBePresent, _assetEditorVersion);
            await _listService.InstallAsync(downloads);
            return null;
        });

        [RelayCommand(CanExecute = nameof(IsIdle))]
        private Task InstallFromFile()
        {
            var dialog = _dialogs.ShowSystemOpenFileDialog(filter: Text("FileFilter") + "|*.zip");
            if (dialog.Result == false || dialog.FilePaths.Count == 0)
                return Task.CompletedTask;

            return InstallAsync(Path.GetFileName(dialog.FilePaths[0]), async () =>
            {
                var plugin = await Task.Run(() => Unpack(dialog.FilePaths[0]));
                if (_changes.FindUnmanaged(plugin.Manifest.Id) is { Source: PluginSource.BuiltIn } builtIn)
                {
                    _installer.Discard(plugin);
                    throw new PluginInstallException(Text("BuiltInId", builtIn.Name, builtIn.Id));
                }
                // The list was downloaded when the tab opened, or it's the one saved last time
                if (new PluginRevocations(_all).ReasonFor(plugin.Manifest.Id, plugin.Manifest.Version) is { } reason)
                {
                    _installer.Discard(plugin);
                    throw new PluginInstallException(Text("Revoked", reason));
                }

                _installer.Stage(plugin);
                var missing = plugin.Manifest.DependsOn.Where(x => _changes.WillBePresent(x) == false).Select(NameOf).ToList();
                return missing.Count == 0 ? null : Text("AlsoNeeds", plugin.Manifest.Name, string.Join(", ", missing));
            });
        }

        UnpackedPlugin Unpack(string path)
        {
            try
            {
                using var zip = File.OpenRead(path);
                return _installer.Unpack(zip);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new PluginInstallException(e.Message, e);
            }
        }

        // install returns what to say afterwards, if anything
        async Task InstallAsync(string name, Func<Task<string?>> install)
        {
            IsBusy = true;
            Message = Text("Installing", name);
            try
            {
                var message = await install();
                _changes.OnInstalled();
                Message = message;
            }
            catch (PluginInstallException e)
            {
                Message = Text("InstallFailed", name, e.Message);
            }
            finally
            {
                IsBusy = false;
            }
        }

        [RelayCommand]
        private void Remove(PluginBrowserItem item)
        {
            if (_changes.FindInstalled(item.Plugin.Id) is { } installed)
                _changes.Remove(installed);
        }

        // PluginList only lets https addresses through
        [RelayCommand]
        private static void OpenRepo(PluginBrowserItem item) => Process.Start(new ProcessStartInfo(item.Plugin.Repo.AbsoluteUri) { UseShellExecute = true });
    }

    /// <summary>A plugin in the online list, as it is for this AssetEditor and what's installed. Null hides a field.</summary>
    public sealed class PluginBrowserItem
    {
        public ListedPlugin Plugin { get; }
        public string Name => Plugin.Name;
        public string Author => Plugin.Author;
        public string? Description => PluginListItem.NullIfEmpty(Plugin.Description);
        /// <summary>The version on offer, or the newest one if there's none for this AssetEditor.</summary>
        public Version Version { get; }
        public Version BuiltFor { get; }
        public string Published { get; }
        public string? DependsOn { get; }
        public string? InstalledVersion { get; }
        public string Status { get; }
        /// <summary>More about the status, or a warning about the version.</summary>
        public string? Note { get; }
        public string InstallText { get; }
        public bool CanInstall { get; }
        public bool CanRemove { get; }

        public PluginBrowserItem(ListedPlugin plugin, string? dependsOn, PluginChangesViewModel changes, Version assetEditorVersion, Func<string, object[], string> text)
        {
            var offered = plugin.ChooseRelease(assetEditorVersion);
            var release = offered ?? plugin.Releases[0];
            var installed = changes.FindInstalled(plugin.Id);
            var unmanaged = changes.FindUnmanaged(plugin.Id);
            // A version that can't be read counts as older
            var isNewer = offered != null && (installed == null || PluginList.ParseVersion(installed.Version) is not { } version || version < offered.Version);

            Plugin = plugin;
            Version = release.Version;
            BuiltFor = release.AssetEditorVersion;
            Published = release.Published;
            DependsOn = dependsOn;
            InstalledVersion = (unmanaged ?? installed)?.Version;
            InstallText = text(installed == null ? "Install" : "Update", []);

            if (changes.FindPending(plugin.Id) is { } pending)
            {
                Status = text(pending.Install == null ? "Status.Removing" : "Status.Installing", []);
            }
            else if (unmanaged != null)
            {
                Status = text("Status.Installed", []);
                Note = text("Unmanaged", [unmanaged.Folder ?? "AssetEditor.exe"]);
            }
            else
            {
                CanRemove = installed != null;
                CanInstall = isNewer;
                Status = installed != null
                    ? text(isNewer ? "Status.Update" : "Status.Installed", [])
                    : text(isNewer ? "Status.NotInstalled" : "Status.NeedsNewer", []);
                if (offered == null)
                    Note = text("NeedsNewer", [release.AssetEditorVersion, assetEditorVersion]);
                else if (isNewer && offered.AssetEditorVersion != assetEditorVersion)
                    Note = text("BuiltForOlder", [offered.AssetEditorVersion, assetEditorVersion]);
            }
        }
    }
}
