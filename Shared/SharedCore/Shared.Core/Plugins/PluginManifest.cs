using System.Text.Json;
using System.Text.Json.Serialization;

namespace Shared.Core.Plugins
{
    /// <summary>The plugin.json that Editors/Plugin.props writes beside a plugin's DLL. The host reads it before it loads
    /// any of the plugin's code, so a disabled plugin is listed without being loaded.</summary>
    /// <param name="Id">The same id as the plugin class's <see cref="PluginInfo.Id"/>.</param>
    /// <param name="Name">The English name shown in the plugin list.</param>
    /// <param name="Version">The plugin's own version.</param>
    /// <param name="AssetEditorVersion">The version of AssetEditor the plugin was built against.</param>
    /// <param name="EntryAssembly">The DLL, beside plugin.json, whose [assembly: AssetEditorPlugin] names the plugin.</param>
    /// <param name="DependsOn">Ids of plugins this one needs loaded first.</param>
    /// <param name="Description">What the plugin is for, in English, shown in Settings > Plugins.</param>
    /// <param name="Author">Who made it.</param>
    /// <param name="HelpPage">A web address, or a file path relative to the plugin's folder, that documents it.</param>
    public sealed record PluginManifest(
        string Id,
        string Name,
        string Version,
        string AssetEditorVersion,
        string EntryAssembly,
        IReadOnlyList<string>? DependsOn = null,
        string? Description = null,
        string? Author = null,
        string? HelpPage = null)
    {
        public const string FileName = "plugin.json";

        static readonly JsonSerializerOptions s_options = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        public IReadOnlyList<string> DependsOn { get; init; } = DependsOn ?? [];

        /// <summary>Reads a plugin.json.</summary>
        /// <exception cref="InvalidDataException">It isn't valid JSON, or a required field is missing.</exception>
        public static PluginManifest Parse(string json)
        {
            PluginManifest? manifest;
            try
            {
                manifest = JsonSerializer.Deserialize<PluginManifest>(json, s_options);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"{FileName} isn't valid: {e.Message}", e);
            }

            if (manifest == null)
                throw new InvalidDataException($"{FileName} is empty");

            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(manifest.Id)) missing.Add("id");
            if (string.IsNullOrWhiteSpace(manifest.Name)) missing.Add("name");
            if (string.IsNullOrWhiteSpace(manifest.Version)) missing.Add("version");
            if (string.IsNullOrWhiteSpace(manifest.AssetEditorVersion)) missing.Add("assetEditorVersion");
            if (string.IsNullOrWhiteSpace(manifest.EntryAssembly)) missing.Add("entryAssembly");
            if (missing.Count != 0)
                throw new InvalidDataException($"{FileName} is missing {string.Join(", ", missing)}");

            return manifest;
        }

        public string ToJson() => JsonSerializer.Serialize(this, s_options);
    }
}
