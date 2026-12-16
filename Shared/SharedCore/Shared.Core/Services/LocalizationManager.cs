using System.Reflection;
using System.Text.Json;

namespace Shared.Core.Services
{
    /// <summary>A plugin's own Language_&lt;code&gt;.json files, embedded in <paramref name="Assembly"/> with the logical
    /// name Language_&lt;code&gt;.json. The host registers one for each plugin it loads.</summary>
    /// <param name="Owner">Who the strings belong to, for the log.</param>
    public record LanguageResources(string Owner, Assembly Assembly)
    {
        /// <summary>The embedded file for a language, or null if the plugin has none for it.</summary>
        public Stream? Open(string languageCode)
        {
            var fileName = $"Language_{languageCode}.json";
            var name = Assembly.GetManifestResourceNames()
                .FirstOrDefault(x => x.Equals(fileName, StringComparison.OrdinalIgnoreCase) || x.EndsWith("." + fileName, StringComparison.OrdinalIgnoreCase));
            return name == null ? null : Assembly.GetManifestResourceStream(name);
        }
    }

    /// <summary>The UI strings: the host's Language_&lt;code&gt;.json beside the exe, merged with the files each plugin
    /// embeds. A key the selected language lacks falls back to English.</summary>
    public class LocalizationManager
    {
        const string English = "en";

        private readonly ILogger _logger = Logging.Create<LocalizationManager>();
        private readonly IReadOnlyList<LanguageResources> _pluginResources;
        private readonly IMessageDialogs? _messageDialogs;

        private Dictionary<string, string> _strings = [];
        private string _selectedLangauge = "Not set";

        public string SelectedLangauge { get => _selectedLangauge; }

        // Only logs its errors
        public LocalizationManager() : this([], null) { }

        public LocalizationManager(IEnumerable<LanguageResources> pluginResources, IMessageDialogs? messageDialogs)
        {
            _messageDialogs = messageDialogs;
            _pluginResources = pluginResources.ToList();
        }

        public List<string> GetPossibleLanguages()
        {
            var langaugeFiles = Directory.GetFiles(AppContext.BaseDirectory, "Language_*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .Select(name => name!.Substring("Language_".Length).ToLower())
                .ToList();

            _logger.Here().Information($"Found language files: {string.Join(", ", langaugeFiles)}");
            return langaugeFiles;
        }

        public void LoadLanguage(string languageCode)
        {
            _selectedLangauge = languageCode.ToLower();

            var languageFile = Path.Combine(AppContext.BaseDirectory, $"Language_{_selectedLangauge}.json");
            if (File.Exists(languageFile) == false)
            {
                _messageDialogs?.ShowDialogBox($"Language file for code '{_selectedLangauge}' not found.");
                _logger.Here().Error($"Language file for code '{_selectedLangauge}' not found in {AppContext.BaseDirectory}");
                return;
            }

            try
            {
                var strings = LoadCoreFile(languageFile);
                if (strings == null || strings.Count == 0)
                {
                    _messageDialogs?.ShowDialogBox($"Failed to parse langauge file {_selectedLangauge}");
                    _logger.Here().Error($"Failed to parse langauge file {_selectedLangauge}");

                    _strings = [];
                    return;
                }

                foreach (var resources in _pluginResources)
                    AddPluginStrings(strings, resources, _selectedLangauge);

                if (_selectedLangauge != English)
                    AddEnglishFallback(strings);

                _strings = strings;
            }
            catch (Exception ex)
            {
                _messageDialogs?.ShowDialogBox($"Failed to load language file: {ex.Message}");
                _logger.Here().Error($"Failed to load language file: {ex.Message}");
            }
        }

        static Dictionary<string, string>? LoadCoreFile(string path) => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));

        void AddPluginStrings(Dictionary<string, string> strings, LanguageResources resources, string languageCode)
        {
            Dictionary<string, string>? pluginStrings;
            try
            {
                using var stream = resources.Open(languageCode);
                if (stream == null)
                    return;
                pluginStrings = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            }
            catch (Exception e)
            {
                _logger.Here().Error($"Failed to read the {languageCode} language file of {resources.Owner}: {e.Message}");
                return;
            }

            foreach (var (key, value) in pluginStrings ?? [])
            {
                if (strings.TryAdd(key, value) == false)
                    _logger.Here().Warning($"{resources.Owner}'s {languageCode} language file repeats the key {key}, which is already defined. The first one is used.");
            }
        }

        // Each key the selected language lacks, from core or a plugin, gets its English text
        void AddEnglishFallback(Dictionary<string, string> strings)
        {
            var englishFile = Path.Combine(AppContext.BaseDirectory, $"Language_{English}.json");
            var english = File.Exists(englishFile) ? LoadCoreFile(englishFile) ?? [] : [];
            foreach (var resources in _pluginResources)
                AddPluginStrings(english, resources, English);

            foreach (var (key, value) in english)
                strings.TryAdd(key, value);
        }

        public string? GetToolTip(string key) => _strings.GetValueOrDefault($"{key}.ToolTip");

        public string Get(string key)
        {
            if (_strings.TryGetValue(key, out var value))
                return value;

            _logger.Here().Error($"Failed to load language code {key} for language {_selectedLangauge}");
            return key;
        }
    }
}
