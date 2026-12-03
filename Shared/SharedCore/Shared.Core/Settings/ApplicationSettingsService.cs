using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework;
using Shared.Core.Misc;
using Shared.Core.PackFiles.Models;

namespace Shared.Core.Settings
{
    public enum CameraControlMode
    {
        BlenderStyle,
        AssetEditorStyle,
    }

    public record RecentPackFileInfo(string Path, PackFileContainerType ContainerType, bool IsReadOnly);

    public class ApplicationSettings
    {
        public record GamePathPair(GameTypeEnum Game, string Path);

        // Kitbash save dialog choices. Stored by name: the enums are in GameWorld, which Shared.Core can't reference
        public record ModelSaveDefaults(GameTypeEnum Game, string GeometryStrategy, string MaterialStrategy, string LodStrategy, bool OnlySaveVisible);

        public ObservableCollection<RecentPackFileInfo> RecentPackFiles { get; set; } = [];
        public ThemeType Theme { get; set; } = ThemeType.DarkTheme;
        public BackgroundColour RenderEngineBackgroundColour { get; set; } = BackgroundColour.DarkGrey;
        public bool StartMaximised { get; set; } = false;
        public List<GamePathPair> GameDirectories { get; set; } = [];
        public GameTypeEnum CurrentGame { get; set; } = GameTypeEnum.Warhammer3;
        public bool LoadCaPacksByDefault { get; set; } = true;
        public bool ShowCAWemFiles { get; set; } = false;
        public bool IsFirstTimeStartingApplication { get; set; } = true;
        public bool IsDeveloperRun { get; set; } = false;
        public bool OnlyLoadLod0ForReferenceMeshes { get; set; } = true;
        public int VisualEditorsGridSize { get; set; } = 10;
        public Vector3 VertexSelectionColour { get; set; } = new Vector3(1.0f, 0.47f, 0.0f);
        public string SelectedLangauge { get; set; } = "en";
        public CameraControlMode CameraControlMode { get; set; } = CameraControlMode.AssetEditorStyle;
        public List<ModelSaveDefaults> ModelSaveDefaultsPerGame { get; set; } = [];

        // Opening a .pack for editing in place instead of through a project folder. Off by default.
        public bool EnableDirectPackEditing { get; set; } = false;

        // With direct editing, the first save after a pack is opened or reloaded keeps the version on disk
        // next to it as <name>.pack1, like Blender's .blend1
        public bool BackupPacksOnFirstSave { get; set; } = true;

        // Each plugin's own settings, keyed by plugin id (IPluginRegistrar.AddSettings). Sections of plugins that
        // aren't loaded are kept as they are.
        public Dictionary<string, JsonElement> Plugins { get; set; } = [];

        // Fields this version doesn't have: retired ones a plugin can migrate (IMigratesRetiredSettings), or ones
        // a newer version added. Written back unchanged.
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? OtherFields { get; set; }
    }

    public class ApplicationSettingsService
    {
        private readonly ILogger _logger = Logging.Create<ApplicationSettingsService>();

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

        public ApplicationSettingsService(GameTypeEnum currentGame = GameTypeEnum.Unknown)
        {
            CurrentSettings = new ApplicationSettings() { CurrentGame = currentGame };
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
            if (game == GameTypeEnum.Unknown)
                return null;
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

        public string? GetGamePathForGame(GameTypeEnum game)
        {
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

            return JsonSerializer.Serialize(CurrentSettings, new JsonSerializerOptions() { WriteIndented = true });
        }

        /// <summary>Replaces the settings with the given JSON, as <see cref="Load"/> does with the file's.</summary>
        public void LoadFromJson(string json)
        {
            var settings = JsonSerializer.Deserialize<ApplicationSettings>(json);
            if (settings == null)
                _logger.Here().Information($"Failed to load settings - json parsing error.");
            else
                CurrentSettings = settings;

            _logger.Here().Information($"Settings loaded.");
            ValidateRecentPackFilePaths();
            ValidateSettings();
        }

        public void Load()
        {
            if (File.Exists(SettingsFile))
            {
                try
                {
                    LoadFromJson(File.ReadAllText(SettingsFile));
                }
                catch (Exception ex)
                {
                    _logger.Here().Error($"Failed to load settings at {SettingsFile} due to {ex.Message}. Creating default settings");
                    CurrentSettings = new ApplicationSettings();
                    Save();
                }
            }
            else
            {
                _logger.Here().Warning("No settings found, saving default settings and using that");
                CurrentSettings = new ApplicationSettings();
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


        void ValidateSettings()
        {
            var areSettingsValid = true;
            List<string> settingsError = [];

            if (Enum.IsDefined(CurrentSettings.Theme) == false)
            {
                settingsError.Add($"Unkown theme setting - {CurrentSettings.Theme}");
                areSettingsValid = false;
            }

            if (Enum.IsDefined(CurrentSettings.RenderEngineBackgroundColour) == false)
            {
                settingsError.Add($"Unkown RenderEngineBackgroundColour setting - {CurrentSettings.RenderEngineBackgroundColour}");
                areSettingsValid = false;
            }

            if (Enum.IsDefined(CurrentSettings.CurrentGame) == false)
            {
                settingsError.Add($"Unkown CurrentGame setting - {CurrentSettings.CurrentGame}");
                areSettingsValid = false;
            }

            foreach (var currentGameDir in CurrentSettings.GameDirectories)
            {
                if (Enum.IsDefined(currentGameDir.Game) == false)
                {
                    settingsError.Add($"Unkown GameDir setting - {currentGameDir.Game}");
                    areSettingsValid = false;
                }
            }

            if (areSettingsValid)
            {
                _logger.Here().Information("Settings validated - no errors found");
                return;
            }

            _logger.Here().Error($"Settings contained errors:\n{string.Join("\n", settingsError)}");
            _logger.Here().Error($"Creating new settings file");
            CurrentSettings = new ApplicationSettings();
            Save();
        }
    }
}
