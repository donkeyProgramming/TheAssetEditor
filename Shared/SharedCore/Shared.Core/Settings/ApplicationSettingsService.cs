using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework;
using Shared.Core.Games;
using Shared.Core.Misc;
using Game = Shared.Core.Games.Game;

namespace Shared.Core.Settings
{
    public record RecentPackFileInfo(string Path, PackFileContainerType ContainerType, bool IsReadOnly);

    public class ApplicationSettings
    {
        public record GamePathPair(Game Game, string Path);

        public ObservableCollection<RecentPackFileInfo> RecentPackFiles { get; set; } = [];
        public ThemeType Theme { get; set; } = ThemeType.DarkTheme;
        public BackgroundColour RenderEngineBackgroundColour { get; set; } = BackgroundColour.DarkGrey;
        public bool StartMaximised { get; set; } = false;
        public List<GamePathPair> GameDirectories { get; set; } = [];
        // The game specified determines pack file read and write and how tools handle some files.
        public Game CurrentGame { get; set; } = Game.Warhammer3;
        public bool LoadCaPacksByDefault { get; set; } = true;
        public bool ShowCAWemFiles { get; set; } = false;
        public bool IsFirstTimeStartingApplication { get; set; } = true;
        public bool IsDeveloperRun { get; set; } = false;
        public bool OnlyLoadLod0ForReferenceMeshes { get; set; } = true;
        public int VisualEditorsGridSize { get; set; } = 10;
        public Vector3 VertexSelectionColour { get; set; } = new Vector3(1.0f, 0.47f, 0.0f);
        public string SelectedLangauge { get; set; } = "en";

        // Opening a .pack for editing in place instead of through a project folder. Off by default.
        public bool EnableDirectPackEditing { get; set; } = false;

        // With direct editing, the first save after a pack is opened or reloaded keeps the version on disk
        // next to it as <name>.pack1, like Blender's .blend1
        public bool BackupPacksOnFirstSave { get; set; } = true;

        // Each plugin's own settings, keyed by plugin id (IPluginRegistrar.AddSettings). Sections of plugins that
        // aren't loaded are kept as they are.
        public Dictionary<string, JsonElement> Plugins { get; set; } = [];

        // Ids of the folder plugins turned off in Settings > Plugins. A plugin that isn't listed loads, so one the user
        // drops into the Plugins folder is on. PluginDiscovery.ReadDisabledPlugins reads it before the services are built.
        public List<string> DisabledPlugins { get; set; } = [];

        // Fields this version doesn't have: retired ones a plugin can migrate (IMigratesRetiredSettings), or ones
        // a newer version added. Written back unchanged.
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? OtherFields { get; set; }
    }

    public class ApplicationSettingsService
    {
        private readonly ILogger _logger = Logging.Create<ApplicationSettingsService>();

        // Enums are saved by name, so adding or reordering enum members can't change what a saved setting means
        private static readonly JsonSerializerOptions s_jsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() },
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

        public GameInformation GameInformation => GameInformationDatabase.GetGameById(CurrentSettings.CurrentGame);

        public ApplicationSettingsService(Game? currentGame = null)
        {
            CurrentSettings = new ApplicationSettings();
            if (currentGame.HasValue)
                CurrentSettings.CurrentGame = currentGame.Value;
        }

        /// <summary>The plugin's section of the settings, read the first time it's asked for and the same object
        /// after that, until the settings are loaded again. A section that doesn't exist yet starts from
        /// <c>new T()</c>, migrated from retired fields if <typeparamref name="T"/> implements
        /// <see cref="IMigratesRetiredSettings"/>.</summary>
        public T GetPluginSettings<T>(string pluginId) where T : class, new()
        {
            lock (_pluginSettings)
            {
                if (_pluginSettings.TryGetValue(pluginId, out var existing))
                {
                    if (existing is T typed)
                        return typed;
                    throw new InvalidOperationException($"Plugin settings '{pluginId}' were asked for as {typeof(T).Name}, but are {existing.GetType().Name}");
                }

                var settings = ReadPluginSettings<T>(pluginId);
                _pluginSettings[pluginId] = settings;
                return settings;
            }
        }

        T ReadPluginSettings<T>(string pluginId) where T : class, new()
        {
            if (CurrentSettings.Plugins.TryGetValue(pluginId, out var json) == false)
            {
                var created = new T();
                if (created is IMigratesRetiredSettings migrating)
                    migrating.Migrate(new RetiredSettingsFields(CurrentSettings.OtherFields));
                return created;
            }

            try
            {
                return json.Deserialize<T>() ?? new T();
            }
            catch (JsonException ex)
            {
                // Keep what's on disk rather than overwrite it with the defaults on the next save
                _logger.Here().Error($"Failed to read the settings of plugin '{pluginId}', using the defaults and leaving the saved ones as they are: {ex.Message}");
                _unreadablePluginSections.Add(pluginId);
                return new T();
            }
        }

        public string? GetGamePathForCurrentGame()
        {
            var game = CurrentSettings.CurrentGame;
            return GetGamePathForGame(game);
        }

        public void AddRecentlyOpenedPackFile(string path, PackFileContainerType containerType, bool isReadOnly)
        {
            var recentPackFiles = CurrentSettings.RecentPackFiles;
            var newEntry = new RecentPackFileInfo(path, containerType, isReadOnly);

            if (recentPackFiles.Any() && recentPackFiles.Last() == newEntry)
                return;

            var existing = recentPackFiles.FirstOrDefault(x => x.Path == path);
            if (existing != null)
                recentPackFiles.Remove(existing);

            recentPackFiles.Add(newEntry);

            if (recentPackFiles.Count > 15)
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
                        CurrentSettings.Plugins[pluginId] = JsonSerializer.SerializeToElement(settings, settings.GetType());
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
                LoadFromJson(json);
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException)
            {
                _logger.Here().Error($"Unable to read the settings, resetting them to the defaults: {exception.Message}");
                CurrentSettings = new ApplicationSettings();
                HasResetUnreadableSettings = true;
                Save();
            }
        }

        void ValidateRecentPackFilePaths()
        {
            var recentPackFiles = CurrentSettings.RecentPackFiles;
            var invalidPacks = recentPackFiles.Where(x => !File.Exists(x.Path) && !Directory.Exists(x.Path)).ToList();

            foreach (var invalid in invalidPacks)
                recentPackFiles.Remove(invalid);
        }


        static void ValidateSettings(ApplicationSettings settings)
        {
            List<string> settingsErrors = [];

            if (GameInformationDatabase.Games.ContainsKey(settings.CurrentGame) == false)
                settingsErrors.Add($"Unsupported CurrentGame setting - {settings.CurrentGame}");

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
