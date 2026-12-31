using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework;
using Shared.Core.Games;
using Shared.Core.Misc;
using Shared.Core.PackFiles.Models;
using Game = Shared.Core.Games.Game;

namespace Shared.Core.Settings
{
    public record RecentPackFileInfo(string Path, PackFileContainerType ContainerType, bool IsReadOnly);

    public class ApplicationSettings
    {
        public record GamePathPair(Game Game, string Path);

        internal static readonly Vector3 DefaultVertexSelectionColour = new(1.0f, 0.47f, 0.0f);

        public ObservableCollection<RecentPackFileInfo> RecentPackFiles { get; set; } = [];

        // How many packs and projects File > Open Recent lists. 0 lists none
        public int MaxRecentPackFiles { get; set; } = 15;
        public ThemeType Theme { get; set; } = ThemeType.DarkTheme;
        public BackgroundColour RenderEngineBackgroundColour { get; set; } = BackgroundColour.DarkGrey;
        public bool StartMaximised { get; set; } = false;

        // Asks GitHub for a newer release at startup and offers it. Nothing is installed unless the user clicks Update
        public bool CheckForUpdatesAtStartup { get; set; } = true;

        // The release the user chose to skip in the update window, e.g. "0.81". A newer one than it is offered again
        public string? SkippedUpdateVersion { get; set; }

        // Debug messages in the log file too, for a bug report
        public bool DetailedLogging { get; set; } = false;

        // Log files older than this are deleted at startup. 0 keeps them all
        public int KeepLogsForDays { get; set; } = 30;
        public List<GamePathPair> GameDirectories { get; set; } = [];
        // The game specified determines pack file read and write and how editors handle some files.
        public Game ActiveGame { get; set; } = Game.Warhammer3;

        // Which languages' packs are loaded with a game's files.
        public GameLanguage GameLanguage { get; set; } = GameLanguage.SameAsGame;
        public bool LoadCaPacksByDefault { get; set; } = true;
        public bool ShowCAWemFiles { get; set; } = false;
        public bool IsFirstTimeStartingApplication { get; set; } = true;
        public bool OnlyLoadLod0ForReferenceMeshes { get; set; } = true;
        public int VisualEditorsGridSize { get; set; } = 10;

        // Multipliers for the 3D view's own Alt + mouse camera, 1 being the original speed
        public float CameraZoomSpeed { get; set; } = 1;
        public float CameraOrbitSpeed { get; set; } = 1;
        public float CameraPanSpeed { get; set; } = 1;
        public bool InvertCameraZoom { get; set; } = false;
        [JsonConverter(typeof(VertexSelectionColourJsonConverter))]
        public Vector3 VertexSelectionColour { get; set; } = DefaultVertexSelectionColour;
        public string SelectedLangauge { get; set; } = "en";

        // Open Pack opens a pack ready to edit instead of read-only
        public bool AlwaysEditPacksDirectly { get; set; } = false;

        // Each plugin's own settings, keyed by plugin id (IPluginRegistrar.AddSettings). Sections of plugins that
        // aren't loaded are kept as they are.
        public Dictionary<string, JsonElement> Plugins { get; set; } = [];

        // Ids of the folder plugins turned off in Settings > Plugins. A plugin that isn't listed loads, so one the user
        // drops into the Plugins folder is on. PluginDiscovery.ReadDisabledPlugins reads it before the services are built.
        public List<string> DisabledPlugins { get; set; } = [];

        // Ids of the plugin side panels the user hid with the View menu. A panel that isn't listed shows.
        public List<string> HiddenPanels { get; set; } = [];

        // Fields this version doesn't have, such as ones a newer version added. Written back unchanged.
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? OtherFields { get; set; }
    }

    public class ApplicationSettingsService
    {
        private readonly ILogger _logger = Logging.Create<ApplicationSettingsService>();

        // Enums are saved and read only by name, so adding or reordering enum members can't change what a saved setting means.
        // OldSettingsConverter turns the numbers that 0.79 and earlier saved into names before the settings are read
        private static readonly JsonSerializerOptions s_jsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        };

        public bool HasResetUnreadableSettings { get; private set; }

        public bool AllowSettingsUpdate { get; set; } = false;

        public static string SettingsFile
        {
            get
            {
                return Path.Combine(DirectoryHelper.ApplicationDirectory, "ApplicationSettings.json");
            }
        }

        /// <summary>Where a settings file that couldn't be read is copied before the defaults replace it.</summary>
        public static string UnreadableSettingsFile => SettingsFile + ".unreadable";

        private ApplicationSettings _currentSettings = new();
        public ApplicationSettings CurrentSettings
        {
            get => _currentSettings;
            private set
            {
                _currentSettings = value;
                lock (_pluginSettings)
                {
                    _pluginSettings.Clear();
                    _unreadablePluginSections.Clear();
                }
            }
        }

        // The objects handed out by GetPluginSettings, written into CurrentSettings.Plugins on save
        private readonly Dictionary<string, object> _pluginSettings = [];
        private readonly HashSet<string> _unreadablePluginSections = [];

        public GameInformation GameInformation => GameInformationDatabase.GetGameById(CurrentSettings.ActiveGame);

        public ApplicationSettingsService(Game? activeGame = null)
        {
            CurrentSettings = new ApplicationSettings();
            if (activeGame.HasValue)
                CurrentSettings.ActiveGame = activeGame.Value;
        }

        /// <summary>The plugin's section of the settings, read the first time it's asked for and the same object
        /// after that, until the settings are loaded again. A section that doesn't exist yet starts from
        /// <c>new T()</c>.</summary>
        public T GetPluginSettings<T>(string pluginId) where T : class, new() => (T)GetPluginSettings(pluginId, typeof(T));

        /// <summary>As <see cref="GetPluginSettings{T}"/>, for a type known only at run time. It needs a public
        /// parameterless constructor.</summary>
        public object GetPluginSettings(string pluginId, Type settingsType)
        {
            lock (_pluginSettings)
            {
                if (_pluginSettings.TryGetValue(pluginId, out var existing))
                {
                    if (settingsType.IsInstanceOfType(existing))
                        return existing;
                    throw new InvalidOperationException($"Plugin settings '{pluginId}' were asked for as {settingsType.Name}, but are {existing.GetType().Name}");
                }

                var settings = ReadPluginSettings(pluginId, settingsType);
                _pluginSettings[pluginId] = settings;
                return settings;
            }
        }

        object ReadPluginSettings(string pluginId, Type settingsType)
        {
            if (CurrentSettings.Plugins.TryGetValue(pluginId, out var json) == false)
                return Activator.CreateInstance(settingsType)!;

            try
            {
                return json.Deserialize(settingsType, s_jsonOptions) ?? Activator.CreateInstance(settingsType)!;
            }
            catch (JsonException ex)
            {
                // Keep what's on disk rather than overwrite it with the defaults on the next save
                _logger.Here().Error($"Failed to read the settings of plugin '{pluginId}', using the defaults and leaving the saved ones as they are: {ex.Message}");
                _unreadablePluginSections.Add(pluginId);
                return Activator.CreateInstance(settingsType)!;
            }
        }

        /// <summary>A copy of the plugin's settings, for a page to change without touching the live ones until
        /// <see cref="ApplyPluginSettings"/>.</summary>
        public object CreatePluginSettingsCopy(string pluginId, Type settingsType)
        {
            var live = GetPluginSettings(pluginId, settingsType);
            return JsonSerializer.Deserialize(JsonSerializer.Serialize(live, settingsType), settingsType) ?? Activator.CreateInstance(settingsType)!;
        }

        /// <summary>Copies the values of <paramref name="edited"/>, from <see cref="CreatePluginSettingsCopy"/>, into
        /// the live settings, which stay the same object for the services that hold them. Does nothing when nothing
        /// changed, so a section that couldn't be read isn't overwritten with the defaults just because the window was
        /// saved. Returns whether anything changed. Call <see cref="Save"/> to write them to disk.</summary>
        public bool ApplyPluginSettings(string pluginId, object edited)
        {
            var settingsType = edited.GetType();
            var live = GetPluginSettings(pluginId, settingsType);
            if (JsonSerializer.Serialize(live, settingsType) == JsonSerializer.Serialize(edited, settingsType))
                return false;

            // The properties JSON reads and writes: public, with a getter and a setter
            var properties = settingsType.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                .Where(x => x.CanRead && x.CanWrite && x.GetIndexParameters().Length == 0 && x.SetMethod!.IsPublic);
            foreach (var property in properties)
                property.SetValue(live, property.GetValue(edited));

            lock (_pluginSettings)
                _unreadablePluginSections.Remove(pluginId);
            return true;
        }

        public string? GetGamePathForActiveGame()
        {
            var game = CurrentSettings.ActiveGame;
            return GetGamePathForGame(game);
        }

        public void AddRecentlyOpenedPackFile(string path, PackFileContainerType containerType, bool isReadOnly)
        {
            var recentPackFiles = CurrentSettings.RecentPackFiles;
            var newEntry = new RecentPackFileInfo(path, containerType, isReadOnly);

            if (recentPackFiles.Any() && recentPackFiles.Last() == newEntry)
                return;

            foreach (var existing in recentPackFiles.Where(x => x.Path == path || IsEarlierEntryOfProject(x, newEntry)).ToList())
                recentPackFiles.Remove(existing);

            recentPackFiles.Add(newEntry);
            TrimRecentPackFiles();
        }

        // Projects used to be listed by their folder, and a project file can have been renamed
        private static bool IsEarlierEntryOfProject(RecentPackFileInfo entry, RecentPackFileInfo project)
        {
            if (entry.ContainerType != PackFileContainerType.SystemFolder || project.ContainerType != PackFileContainerType.SystemFolder)
                return false;

            var folder = Path.GetDirectoryName(project.Path);
            return entry.Path == folder || (Path.GetDirectoryName(entry.Path) == folder && Path.Exists(entry.Path) == false);
        }

        // What Reset to defaults keeps: the language, the plugins' settings and on/off state, and what isn't on the
        // settings window. Unknown fields, which a newer version wrote, are kept too.
        static readonly HashSet<string> s_keptOnReset =
        [
            nameof(ApplicationSettings.SelectedLangauge),
            nameof(ApplicationSettings.Plugins),
            nameof(ApplicationSettings.DisabledPlugins),
            nameof(ApplicationSettings.HiddenPanels),
            nameof(ApplicationSettings.RecentPackFiles),
            nameof(ApplicationSettings.SkippedUpdateVersion),
            nameof(ApplicationSettings.IsFirstTimeStartingApplication),
            nameof(ApplicationSettings.OtherFields),
        ];

        /// <summary>Settings > Reset to defaults: every other setting, the game folders included, goes back to its
        /// default. The settings object stays the same one, so what holds it sees the change.</summary>
        public void ResetToDefaults()
        {
            var defaults = new ApplicationSettings();
            foreach (var property in typeof(ApplicationSettings).GetProperties())
            {
                if (property.CanWrite && !s_keptOnReset.Contains(property.Name))
                    property.SetValue(CurrentSettings, property.GetValue(defaults));
            }
            TrimRecentPackFiles();
        }

        /// <summary>Drops the oldest recent packs past <see cref="ApplicationSettings.MaxRecentPackFiles"/>.</summary>
        public void TrimRecentPackFiles()
        {
            var recentPackFiles = CurrentSettings.RecentPackFiles;
            while (recentPackFiles.Count > Math.Max(0, CurrentSettings.MaxRecentPackFiles))
                recentPackFiles.RemoveAt(0);
        }

        public string? GetGamePathForGame(Game game)
        {
            GameInformationDatabase.GetGameById(game);
            var gameDirInfo = CurrentSettings.GameDirectories.FirstOrDefault(x => x.Game == game);
            return gameDirInfo?.Path;
        }

        public void Save()
        {
            if (AllowSettingsUpdate == false)
                return;
            _logger.Here().Information($"Saving settings file {SettingsFile}");

            File.WriteAllText(SettingsFile, ToJson());
        }

        /// <summary>The settings as they'd be saved, with the plugin settings handed out so far written in.</summary>
        public string ToJson()
        {
            lock (_pluginSettings)
            {
                foreach (var (pluginId, settings) in _pluginSettings)
                {
                    if (_unreadablePluginSections.Contains(pluginId) == false)
                        CurrentSettings.Plugins[pluginId] = JsonSerializer.SerializeToElement(settings, settings.GetType(), s_jsonOptions);
                }
            }

            return JsonSerializer.Serialize(CurrentSettings, s_jsonOptions);
        }

        /// <summary>Replaces the settings with the given JSON. Throws if the JSON isn't valid settings.</summary>
        public void LoadFromJson(string json)
        {
            var settings = JsonSerializer.Deserialize<ApplicationSettings>(json, s_jsonOptions);
            if (settings == null)
                throw new InvalidDataException("The application settings file must contain a settings object.");
            ValidateSettings(settings);
            CurrentSettings = settings;

            _logger.Here().Information($"Settings loaded.");
            ValidateRecentPackFilePaths();
        }

        public void Load()
        {
            if (File.Exists(SettingsFile))
            {
                LoadFromJsonOrReset(File.ReadAllText(SettingsFile));
            }
            else
            {
                _logger.Here().Warning("No settings found, saving default settings and using that");
                CurrentSettings = new ApplicationSettings();
                Save();
            }
        }

        // Settings that can't be read are replaced with the defaults, which overwrites the saved file
        internal void LoadFromJsonOrReset(string json)
        {
            try
            {
                LoadFromJson(OldSettingsConverter.Convert(json));
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException or ArgumentException)
            {
                _logger.Here().Error($"Unable to read the settings, resetting them to the defaults: {exception.Message}");
                CurrentSettings = new ApplicationSettings();
                HasResetUnreadableSettings = true;
                KeepUnreadableFile();
                Save();
            }
        }

        // So that the game folders and the like can still be copied out of it by hand
        void KeepUnreadableFile()
        {
            if (AllowSettingsUpdate == false)
                return;

            try
            {
                File.Copy(SettingsFile, UnreadableSettingsFile, true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.Here().Error($"Couldn't keep a copy of the unreadable settings: {exception.Message}");
            }
        }

        void ValidateRecentPackFilePaths()
        {
            var recentPackFiles = CurrentSettings.RecentPackFiles;
            var invalidPacks = recentPackFiles.Where(x => Path.Exists(x.Path) == false && IsInProjectFolder(x) == false).ToList();

            foreach (var invalid in invalidPacks)
                recentPackFiles.Remove(invalid);
        }

        // Its project file may only have been renamed, which opening it finds out
        static bool IsInProjectFolder(RecentPackFileInfo entry) =>
            entry.ContainerType == PackFileContainerType.SystemFolder
            && AssetEditorProjectFile.HasProjectFileName(Path.GetFileName(entry.Path))
            && Directory.Exists(Path.GetDirectoryName(entry.Path));


        static void ValidateSettings(ApplicationSettings settings)
        {
            List<string> settingsErrors = [];

            if (GameInformationDatabase.Games.ContainsKey(settings.ActiveGame) == false)
                settingsErrors.Add($"Unsupported ActiveGame setting - {settings.ActiveGame}");

            if (Enum.IsDefined(settings.GameLanguage) == false)
                settingsErrors.Add($"Unknown GameLanguage setting - {settings.GameLanguage}");

            if (Enum.IsDefined(settings.Theme) == false)
                settingsErrors.Add($"Unknown theme setting - {settings.Theme}");

            if (Enum.IsDefined(settings.RenderEngineBackgroundColour) == false)
                settingsErrors.Add($"Unknown RenderEngineBackgroundColour setting - {settings.RenderEngineBackgroundColour}");

            foreach (var gameDirectory in settings.GameDirectories)
            {
                if (GameInformationDatabase.Games.ContainsKey(gameDirectory.Game) == false)
                    settingsErrors.Add($"Unsupported GameDirectories game - {gameDirectory.Game}");
            }

            if (settingsErrors.Count != 0)
                throw new InvalidDataException($"Settings contained errors:\n{string.Join("\n", settingsErrors)}");
        }
    }
}
