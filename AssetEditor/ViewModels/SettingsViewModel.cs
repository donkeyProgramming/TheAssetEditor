using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Input;
using AssetEditor.Hosting.Plugins;
using AssetEditor.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog.Events;
using Shared.Core.Games;
using Shared.Core.Misc;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Ui.BaseDialogs.ColourPickerButton;
using Game = Shared.Core.Games.Game;

namespace AssetEditor.ViewModels
{
    public partial class SettingsViewModel : ObservableObject
    {
        private readonly ApplicationSettingsService _settingsService;
        private readonly LocalizationManager _localizationManager;
        private readonly IStandardDialogs _standardDialogs;

        public ObservableCollection<LanguageOption> AvailableLangauges { get; set; } = [];
        public ObservableCollection<ThemeType> AvailableThemes { get; set; } = [];
        public ObservableCollection<BackgroundColour> RenderEngineBackgroundColours { get; set; } = [];
        public ObservableCollection<Game> Games { get; set; } = [];
        public ObservableCollection<GamePathItem> GameDirectores { get; set; } = [];

        [ObservableProperty] private string _selectedLanguage;
        [ObservableProperty] private ThemeType _currentTheme;
        [ObservableProperty] private BackgroundColour _currentRenderEngineBackgroundColour;
        [ObservableProperty] private int _visualEditorsGridSize;
        [ObservableProperty] private ColourPickerViewModel _vertexSelectionColour;
        [ObservableProperty] private bool _startMaximised;
        [ObservableProperty] private bool _checkForUpdatesAtStartup;
        [ObservableProperty] private Game _activeGame;
        [ObservableProperty] private ObservableCollection<GameLanguageOption> _gameLanguages = [];
        [ObservableProperty] private GameLanguage _gameLanguage;
        [ObservableProperty] private bool _loadCaPacksByDefault;
        [ObservableProperty] private bool _showCAWemFiles;
        [ObservableProperty] private bool _onlyLoadLod0ForReferenceMeshes;
        [ObservableProperty] private bool _alwaysEditPacksDirectly;
        [ObservableProperty] private double _cameraZoomSpeed;
        [ObservableProperty] private double _cameraOrbitSpeed;
        [ObservableProperty] private double _cameraPanSpeed;
        [ObservableProperty] private bool _invertCameraZoom;
        [ObservableProperty] private int _maxRecentPackFiles;
        [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ClearRecentPackFilesCommand))] private int _recentPackFileCount;
        [ObservableProperty] private bool _detailedLogging;
        [ObservableProperty] private int _keepLogsForDays;

        /// <summary>Settings > Storage's folders, each with its size</summary>
        public ObservableCollection<StorageFolderViewModel> StorageFolders { get; } = [];
        public string ApplicationFolder => DirectoryHelper.ApplicationDirectory;

        public PluginChangesViewModel PluginChanges { get; }
        public PluginListViewModel PluginList { get; }
        public PluginBrowserViewModel PluginBrowser { get; }

        /// <summary>The plugins' own pages in Settings > Plugin settings, by plugin name.</summary>
        public ObservableCollection<PluginSettingsPageViewModel> PluginSettingsPages { get; } = [];
        public bool HasPluginSettingsPages => PluginSettingsPages.Count != 0;
        [ObservableProperty] private PluginSettingsPageViewModel? _selectedPluginSettingsPage;

        public SettingsViewModel(ApplicationSettingsService settingsService, LocalizationManager localizationManager, PluginInstaller pluginInstaller,
            PluginListService pluginListService, IStandardDialogs standardDialogs, PluginCatalog? pluginCatalog = null,
            IEnumerable<PluginSettingsPageRegistration>? pluginSettingsPages = null)
        {
            _settingsService = settingsService;
            _localizationManager = localizationManager;
            _standardDialogs = standardDialogs;
            PluginChanges = new PluginChangesViewModel(pluginInstaller, pluginCatalog, settingsService, standardDialogs, localizationManager);
            PluginList = new PluginListViewModel(pluginCatalog, settingsService.CurrentSettings, localizationManager, PluginChanges);
            PluginBrowser = new PluginBrowserViewModel(pluginListService, pluginInstaller, PluginChanges, standardDialogs, localizationManager, new Version(AssetEditorHost.Version));

            AvailableLangauges = new ObservableCollection<LanguageOption>(_localizationManager.GetPossibleLanguages().Select(x => new LanguageOption(x, LanguageName(x))));
            SelectedLanguage = _localizationManager.SelectedLangauge;

            AvailableThemes = new ObservableCollection<ThemeType>((ThemeType[])Enum.GetValues(typeof(ThemeType)));
            CurrentTheme = _settingsService.CurrentSettings.Theme;
            RenderEngineBackgroundColours = new ObservableCollection<BackgroundColour>((BackgroundColour[])Enum.GetValues(typeof(BackgroundColour)));
            CurrentRenderEngineBackgroundColour = _settingsService.CurrentSettings.RenderEngineBackgroundColour;
            VisualEditorsGridSize = _settingsService.CurrentSettings.VisualEditorsGridSize;
            VertexSelectionColour = new ColourPickerViewModel(_settingsService.CurrentSettings.VertexSelectionColour);

            StartMaximised = _settingsService.CurrentSettings.StartMaximised;
            CheckForUpdatesAtStartup = _settingsService.CurrentSettings.CheckForUpdatesAtStartup;
            var selectableGames = GameInformationDatabase.GetSelectableGames(Debugger.IsAttached).OrderBy(game => game.DisplayName).ToList();
            Games = new ObservableCollection<Game>(selectableGames.Select(game => game.Game));
            GameLanguage = _settingsService.CurrentSettings.GameLanguage;
            ActiveGame = _settingsService.CurrentSettings.ActiveGame;
            LoadCaPacksByDefault = _settingsService.CurrentSettings.LoadCaPacksByDefault;
            ShowCAWemFiles = _settingsService.CurrentSettings.ShowCAWemFiles;
            OnlyLoadLod0ForReferenceMeshes = _settingsService.CurrentSettings.OnlyLoadLod0ForReferenceMeshes;
            AlwaysEditPacksDirectly = _settingsService.CurrentSettings.AlwaysEditPacksDirectly;
            CameraZoomSpeed = _settingsService.CurrentSettings.CameraZoomSpeed;
            CameraOrbitSpeed = _settingsService.CurrentSettings.CameraOrbitSpeed;
            CameraPanSpeed = _settingsService.CurrentSettings.CameraPanSpeed;
            InvertCameraZoom = _settingsService.CurrentSettings.InvertCameraZoom;
            MaxRecentPackFiles = _settingsService.CurrentSettings.MaxRecentPackFiles;
            RecentPackFileCount = _settingsService.CurrentSettings.RecentPackFiles.Count;
            DetailedLogging = _settingsService.CurrentSettings.DetailedLogging;
            KeepLogsForDays = _settingsService.CurrentSettings.KeepLogsForDays;

            foreach (var gameInformation in selectableGames)
            {
                GameDirectores.Add(
                    new GamePathItem(standardDialogs, localizationManager)
                    {
                        GameName = $"{gameInformation.DisplayName}",
                        Game = gameInformation.Game,
                        PathHint = GamePathHint(gameInformation),
                        Path = _settingsService.CurrentSettings.GameDirectories.FirstOrDefault(x => x.Game == gameInformation.Game)?.Path
                    });
            }

            var pages = (pluginSettingsPages ?? [])
                .Select(x => new PluginSettingsPageViewModel(x, pluginCatalog?.Plugins.FirstOrDefault(p => p.Id == x.PluginId)?.Name ?? x.PluginId, _settingsService))
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase);
            foreach (var page in pages)
                PluginSettingsPages.Add(page);
            SelectedPluginSettingsPage = PluginSettingsPages.FirstOrDefault();

            AddStorageFolders();

        }


        [RelayCommand]
        private void Save()
        {
            _settingsService.CurrentSettings.Theme = CurrentTheme;
            _settingsService.CurrentSettings.RenderEngineBackgroundColour = CurrentRenderEngineBackgroundColour;
            _settingsService.CurrentSettings.VisualEditorsGridSize = VisualEditorsGridSize;
            _settingsService.CurrentSettings.VertexSelectionColour = VertexSelectionColour.SelectedColour;
            _settingsService.CurrentSettings.StartMaximised = StartMaximised;
            _settingsService.CurrentSettings.CheckForUpdatesAtStartup = CheckForUpdatesAtStartup;
            _settingsService.CurrentSettings.GameLanguage = GameLanguage;
            _settingsService.CurrentSettings.ActiveGame = ActiveGame;
            _settingsService.CurrentSettings.LoadCaPacksByDefault = LoadCaPacksByDefault;
            _settingsService.CurrentSettings.ShowCAWemFiles = ShowCAWemFiles;
            _settingsService.CurrentSettings.SelectedLangauge = SelectedLanguage;
            _settingsService.CurrentSettings.OnlyLoadLod0ForReferenceMeshes = OnlyLoadLod0ForReferenceMeshes;
            // A game that isn't listed here keeps its folder
            _settingsService.CurrentSettings.GameDirectories.RemoveAll(x => GameDirectores.Any(item => item.Game == x.Game));
            _settingsService.CurrentSettings.AlwaysEditPacksDirectly = AlwaysEditPacksDirectly;
            _settingsService.CurrentSettings.CameraZoomSpeed = ClampCameraSpeed(CameraZoomSpeed);
            _settingsService.CurrentSettings.CameraOrbitSpeed = ClampCameraSpeed(CameraOrbitSpeed);
            _settingsService.CurrentSettings.CameraPanSpeed = ClampCameraSpeed(CameraPanSpeed);
            _settingsService.CurrentSettings.InvertCameraZoom = InvertCameraZoom;
            _settingsService.CurrentSettings.MaxRecentPackFiles = Math.Clamp(MaxRecentPackFiles, 0, 100);
            _settingsService.TrimRecentPackFiles();
            _settingsService.CurrentSettings.DetailedLogging = DetailedLogging;
            _settingsService.CurrentSettings.KeepLogsForDays = Math.Max(0, KeepLogsForDays);
            // Takes effect now, unlike most settings, so a problem can be reproduced without restarting
            Logging.SetFileLevel(DetailedLogging ? LogEventLevel.Debug : LogEventLevel.Information);
            PluginList.ApplyTo(_settingsService.CurrentSettings);
            foreach (var page in PluginSettingsPages)
                page.Apply(_settingsService);

            foreach (var item in GameDirectores)
                _settingsService.CurrentSettings.GameDirectories.Add(new ApplicationSettings.GamePathPair(item.Game, item.Path));
           
            _localizationManager.LoadLanguage(SelectedLanguage);
            _settingsService.Save();
            _standardDialogs.ShowDialogBox(_localizationManager.Get("SettingsWindow.RestartNeeded"), _localizationManager.Get("SettingsWindow.SavedTitle"));
        }

        // Shown in a game's empty folder box: that game's own example path where its Steam folder is known
        private string GamePathHint(GameInformation game) => game.SteamInstallFolder is { } folder
            ? string.Format(_localizationManager.Get("SettingsWindow.GameDataPathHint"), game.DisplayName, folder)
            : string.Format(_localizationManager.Get("SettingsWindow.GameDataPathHintNoExample"), game.DisplayName);

        /// <summary>A language as the language list shows it: its name in that language, then its standard tag. The
        /// file codes are AssetEditor's own; "cn" holds Simplified Chinese.</summary>
        public static string LanguageName(string code) => code switch
        {
            "en" => "English (en)",
            "cn" => "简体中文 (zh-Hans)",
            "fr" => "Français (fr)",
            _ => NativeName(code),
        };

        partial void OnActiveGameChanged(Game value)
        {
            List<GameLanguage> languages = [GameLanguage.SameAsGame, .. GameInformationDatabase.GetGameById(value).Languages];
            var gameLanguage = GameLanguage;
            if (languages.Contains(gameLanguage) == false)
                gameLanguage = GameLanguage.SameAsGame;

            GameLanguages = new ObservableCollection<GameLanguageOption>(languages.Select(x => new GameLanguageOption(x, _localizationManager.Get($"SettingsWindow.GameLanguage.{x}"))));
            GameLanguage = gameLanguage;
        }

        // Windows makes up a culture for any well-formed tag, so only the ones it knows are named
        private static string NativeName(string code)
        {
            var culture = CultureInfo.GetCultures(CultureTypes.AllCultures).FirstOrDefault(x => string.Equals(x.Name, code, StringComparison.OrdinalIgnoreCase));
            return culture == null || culture.Name.Length == 0 ? code : $"{culture.NativeName} ({code})";
        }

        /// <summary>Asks, then resets the settings on every tab but the plugins' and saves them. Returns whether it did,
        /// so the window can close: the values it shows are out of date then.</summary>
        public bool ResetToDefaults()
        {
            var answer = _standardDialogs.ShowYesNoBox(_localizationManager.Get("SettingsWindow.ResetQuestion"), _localizationManager.Get("SettingsWindow.ResetButton"));
            if (answer != ShowMessageBoxResult.OK)
                return false;

            _settingsService.ResetToDefaults();
            _settingsService.Save();
            Logging.SetFileLevel(_settingsService.CurrentSettings.DetailedLogging ? LogEventLevel.Debug : LogEventLevel.Information);
            _standardDialogs.ShowDialogBox(_localizationManager.Get("SettingsWindow.RestartNeeded"), _localizationManager.Get("SettingsWindow.SavedTitle"));
            return true;
        }

        // The sliders' range, rounded to their 0.1 steps
        public const double MinCameraSpeed = 0.1, MaxCameraSpeed = 5;
        private static float ClampCameraSpeed(double speed) =>
            double.IsFinite(speed) ? (float)Math.Round(Math.Clamp(speed, MinCameraSpeed, MaxCameraSpeed), 1) : 1;

        // Straight away, like the folders' Clear buttons, not on Save
        [RelayCommand(CanExecute = nameof(HasRecentPackFiles))]
        private void ClearRecentPackFiles()
        {
            _settingsService.CurrentSettings.RecentPackFiles.Clear();
            _settingsService.Save();
            RecentPackFileCount = 0;
        }

        private bool HasRecentPackFiles() => RecentPackFileCount > 0;

        [RelayCommand] private static void OpenApplicationFolder() => DirectoryHelper.OpenOrFocusFolder(DirectoryHelper.ApplicationDirectory);

        private void AddStorageFolders()
        {
            string Text(string key) => _localizationManager.Get(key);
            StorageFolderViewModel Folder(string key, string path, Func<IReadOnlyList<string>> clear) =>
                new(Text($"SettingsWindow.Folder.{key}"), Text($"SettingsWindow.Folder.{key}Tooltip"), path, Text($"SettingsWindow.Folder.{key}ClearTooltip"), clear);

            StorageFolders.Add(Folder("Cache", DirectoryHelper.CacheDirectory, () => ApplicationFolderCleaner.ClearCache(DirectoryHelper.CacheDirectory)));
            StorageFolders.Add(Folder("Logs", DirectoryHelper.LogDirectory, () => { Logging.DeleteAllLogs(DirectoryHelper.LogDirectory); return []; }));
            StorageFolders.Add(Folder("Temp", DirectoryHelper.Temp, () => ApplicationFolderCleaner.ClearFolder(DirectoryHelper.Temp)));
            StorageFolders.Add(Folder("Reports", DirectoryHelper.ReportsDirectory, () => ApplicationFolderCleaner.ClearFolder(DirectoryHelper.ReportsDirectory)));

            foreach (var folder in StorageFolders)
                _ = folder.RefreshSizeAsync();
        }
    }

    public record LanguageOption(string Code, string Name);
    public record GameLanguageOption(GameLanguage Language, string Name);

    public class GamePathItem : NotifyPropertyChangedImpl
    {
        public Game Game { get; set; }

        string _gameName;
        public string GameName { get => _gameName; set => SetAndNotify(ref _gameName, value); }

        string _path;
        public string Path { get => _path; set => SetAndNotify(ref _path, value); }

        public string PathHint { get; init; } = string.Empty;

        public ICommand BrowseCommand { get; set; }

        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;

        public GamePathItem(IStandardDialogs standardDialogs, LocalizationManager localizationManager)
        {
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            BrowseCommand = new RelayCommand(OnBrowse);
        }

        void OnBrowse()
        {
            var dialog = _standardDialogs.ShowSystemFolderBrowserDialog();
            if (dialog.Result)
            {
                Path = dialog.FolderPath;
                var files = Directory.GetFiles(Path);
                var packFiles = files.Count(x => System.IO.Path.GetExtension(x) == ".pack");
                var manifest = files.Count(x => x.Contains("manifest.txt"));

                if (packFiles == 0 && manifest == 0)
                    _standardDialogs.ShowDialogBox(_localizationManager.Get("SettingsWindow.NotAGameFolder"), _localizationManager.Get("SettingsWindow.NotAGameFolderTitle"));
            }
        }
    }
}
