using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Shared.Core.PackFiles.Models
{
    public class PackFileSettings
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() }
        };

        private string? _outputPath;
        private Game _game = Game.Unknown;
        private bool _enablePackFileCorruptionDetection;
        private ObservableCollection<string> _packIgnoredPaths = new();

        public PackFileSettings()
        {
            _packIgnoredPaths.CollectionChanged += OnIgnoredFilesChanged;
        }

        [JsonIgnore]
        public bool SerializeToDisk { get; set; }

        [JsonPropertyName("SaveLocationPath")]
        public string? OutputPath
        {
            get => _outputPath;
            set
            {
                if (_outputPath == value)
                    return;

                _outputPath = value;
            }
        }

        public Game Game
        {
            get => _game;
            set
            {
                if (_game == value)
                    return;

                _game = value;
            }
        }

        public bool EnablePackFileCorruptionDetection
        {
            get => _enablePackFileCorruptionDetection;
            set
            {
                if (_enablePackFileCorruptionDetection == value)
                    return;

                _enablePackFileCorruptionDetection = value;
            }
        }

        [JsonPropertyName("IgnoredFilesWhenSerializing")]
        public ObservableCollection<string> PackIgnoredPaths
        {
            get => _packIgnoredPaths;
            set
            {
                if (ReferenceEquals(_packIgnoredPaths, value))
                    return;

                _packIgnoredPaths.CollectionChanged -= OnIgnoredFilesChanged;
                _packIgnoredPaths = value ?? new ObservableCollection<string>();
                _packIgnoredPaths.CollectionChanged += OnIgnoredFilesChanged;
            }
        }

        // Files and folders in a folder project, relative to it, that AE does not load: they are not in the tree, not watched
        // and not packed. Defaults to .git, so a project kept in git does not pack its history.
        [JsonPropertyName("ExcludedPaths")]
        public List<string> ProjectExcludedPaths { get => _projectExcludedPaths; set => _projectExcludedPaths = value ?? []; }
        private List<string> _projectExcludedPaths = [".git"];

        // What a project's built pack gets in its header. A .pack keeps its own in PFHeader.
        public PackFileCAType PackFileType { get; set; } = PackFileCAType.MOD;
        [JsonPropertyName("DependantFiles")]
        public List<string> Dependencies { get => _dependencies; set => _dependencies = value ?? []; }
        private List<string> _dependencies = [];

        // The header's flags are left out: they describe how the original file was encrypted and timestamped
        public void CopyTypeAndDependencies(IPackFileContainer pack)
        {
            if (pack is not PackFileContainer packFileContainer)
                throw new ArgumentException($"'{pack.Name}' isn't a .pack, so it has no header to copy from.", nameof(pack));

            PackFileType = packFileContainer.Header.PackFileType;
            Dependencies = [.. packFileContainer.Header.DependantFiles];
        }

        public bool IsExcludedFromProject(string relativePath)
        {
            var path = PathNormalization.NormalizeFileName(relativePath).Trim('\\');
            foreach (var excluded in ProjectExcludedPaths)
            {
                var entry = PathNormalization.NormalizeFileName(excluded).Trim('\\');
                if (entry.Length != 0 && (path == entry || path.StartsWith(entry + "\\", StringComparison.Ordinal)))
                    return true;
            }
            return false;
        }

        public void Save()
        {
            if (!SerializeToDisk)
                return;

            throw new InvalidOperationException("Serialized pack-file settings require a target path and file-system access.");
        }

        public void Save(string path, IFileSystemAccess fileSystemAccess)
        {
            if (!SerializeToDisk)
                return;

            var settingsToSerialize = new PackFileSettings
            {
                OutputPath = OutputPath,
                EnablePackFileCorruptionDetection = EnablePackFileCorruptionDetection,
                Game = Game,
                PackIgnoredPaths = new ObservableCollection<string>(NormalizeIgnoredFiles(PackIgnoredPaths)),
                ProjectExcludedPaths = [.. ProjectExcludedPaths],
                PackFileType = PackFileType,
                Dependencies = [.. Dependencies]
            };

            var json = JsonSerializer.Serialize(settingsToSerialize, JsonOptions);
            fileSystemAccess.FileWriteAllBytes(path, Encoding.UTF8.GetBytes(json));
        }

        public void ApplySerializedSettings(PackFileSettings settings)
        {
            OutputPath = settings.OutputPath;
            EnablePackFileCorruptionDetection = settings.EnablePackFileCorruptionDetection;
            Game = settings.Game;
            PackIgnoredPaths = new ObservableCollection<string>(NormalizeIgnoredFiles(settings.PackIgnoredPaths));
            ProjectExcludedPaths = [.. settings.ProjectExcludedPaths ?? []];
            PackFileType = settings.PackFileType;
            Dependencies = [.. settings.Dependencies];
        }

        public static PackFileSettings? Load(string path, IFileSystemAccess fileSystemAccess)
        {
            var settingsBytes = fileSystemAccess.FileReadAllBytes(path);
            var json = Encoding.UTF8.GetString(settingsBytes);
            var settings = JsonSerializer.Deserialize<PackFileSettings>(json, JsonOptions);
            if (settings == null)
                return null;

            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            // Projects saved before the game was saved as Game, where older versions could save it as null
            if (root.TryGetProperty(nameof(Game), out _) == false && root.TryGetProperty("GameVersion", out var legacyGame) && legacyGame.ValueKind != JsonValueKind.Null)
                settings.Game = legacyGame.Deserialize<Game>(JsonOptions);

            if (string.IsNullOrWhiteSpace(settings.OutputPath)
                && root.TryGetProperty("OutputPackFilePath", out var legacyOutputPath) && legacyOutputPath.ValueKind == JsonValueKind.String)
                settings.OutputPath = legacyOutputPath.GetString();

            return settings;
        }

        private static List<string> NormalizeIgnoredFiles(IEnumerable<string>? ignoredFiles)
        {
            return (ignoredFiles ?? [])
                .Where(x => string.IsNullOrWhiteSpace(x) == false)
                .Select(PathNormalization.NormalizeFileName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private void OnIgnoredFilesChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
        }
    }
}
