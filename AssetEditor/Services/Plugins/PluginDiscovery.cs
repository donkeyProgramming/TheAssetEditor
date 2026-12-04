using System.IO;
using System.Text.Json;
using Shared.Core.Misc;
using Shared.Core.Plugins;

namespace AssetEditor.Services.Plugins
{
    /// <summary>A plugin folder: one with a plugin.json. <see cref="Error"/> says why its plugin.json couldn't be
    /// read, and then <see cref="Manifest"/> is null.</summary>
    public sealed record PluginCandidate(string Folder, PluginManifest? Manifest, string? Error = null)
    {
        /// <summary>The manifest's id, or the folder's name when the manifest couldn't be read.</summary>
        public string Id => Manifest?.Id ?? Path.GetFileName(Folder.TrimEnd('\\', '/'));
    }

    /// <summary>Finds the plugins to load from folders, and which ones the user turned off, before the services are
    /// built.</summary>
    public static class PluginDiscovery
    {
        /// <summary>Semicolon-separated folders of dev builds, searched before the Plugins folder. Each is a plugin folder
        /// or a folder of plugin folders.</summary>
        public const string PluginPathsVariable = "ASSETEDITOR_PLUGIN_PATHS";

        /// <summary>The built-in plugins' folder, Plugins beside the exe. The host's build mirrors each PluginReference's
        /// build into it, and publishing copies them there.</summary>
        public static string BuiltInPluginsFolder => Path.Combine(AppContext.BaseDirectory, "Plugins");

        /// <summary>The plugin folders in <paramref name="folder"/> whose entry assembly is one of
        /// <paramref name="assemblyNames"/>, in that list's order, and the names that have no folder there. Other plugins
        /// in it are left out: the folder holds the plugins this build ships, and one a build of another branch left
        /// there isn't one of them. A plugin.json that can't be read is listed, so it shows as failed.</summary>
        public static (IReadOnlyList<PluginCandidate> Found, IReadOnlyList<string> Missing) FindBuiltIn(string folder, IReadOnlyList<string> assemblyNames)
        {
            var found = Find([folder]);
            var ordered = new List<PluginCandidate>();
            var missing = new List<string>();

            foreach (var name in assemblyNames)
            {
                var match = found.FirstOrDefault(x => x.Manifest != null && string.Equals(Path.GetFileNameWithoutExtension(x.Manifest.EntryAssembly), name, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                    ordered.Add(match);
                else
                    missing.Add(name);
            }

            foreach (var candidate in found.Where(x => ordered.Contains(x) == false))
            {
                if (candidate.Manifest == null)
                    ordered.Add(candidate);
                else
                    Logging.CreateStatic(typeof(PluginDiscovery)).Here().Information($"Skipped {candidate.Folder}: AssetEditor doesn't ship a plugin with the DLL {candidate.Manifest.EntryAssembly}");
            }

            return (ordered, missing);
        }

        /// <summary>Where AssetEditor looks for plugins other than its built-in ones: the folders in
        /// <see cref="PluginPathsVariable"/>, then %USERPROFILE%\AssetEditor\Plugins.</summary>
        public static IReadOnlyList<string> DefaultSearchPaths()
        {
            var paths = ParsePluginPaths(Environment.GetEnvironmentVariable(PluginPathsVariable), AppContext.BaseDirectory).ToList();
            paths.Add(DirectoryHelper.PluginsDirectory);
            return paths;
        }

        /// <summary>The folders in a <see cref="PluginPathsVariable"/> value. A relative one is relative to
        /// <paramref name="baseDirectory"/>, the exe's folder, not the working directory, so a launch profile can point
        /// at the repo's dev plugins whichever folder AssetEditor is started from.</summary>
        public static IReadOnlyList<string> ParsePluginPaths(string? value, string baseDirectory)
        {
            if (string.IsNullOrWhiteSpace(value))
                return [];

            return value
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => x.Trim('"'))
                .Where(x => x.Length != 0)
                .Select(x => Path.GetFullPath(Path.IsPathFullyQualified(x) ? x : Path.Combine(baseDirectory, x)))
                .ToList();
        }

        /// <summary>The plugin folders under <paramref name="searchPaths"/>, in order: each path that has a plugin.json is
        /// a plugin folder, otherwise each of its subfolders that has one is, by name. Paths that don't exist are
        /// skipped, and a folder found twice is listed once.</summary>
        public static IReadOnlyList<PluginCandidate> Find(IEnumerable<string> searchPaths)
        {
            var found = new List<PluginCandidate>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var searchPath in searchPaths)
            {
                if (Directory.Exists(searchPath) == false)
                    continue;

                if (File.Exists(Path.Combine(searchPath, PluginManifest.FileName)))
                {
                    Add(searchPath);
                    continue;
                }

                string[] folders;
                try
                {
                    folders = Directory.GetDirectories(searchPath);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Logging.CreateStatic(typeof(PluginDiscovery)).Here().Error($"Couldn't list the plugin folders in {searchPath}: {e.Message}");
                    continue;
                }

                foreach (var folder in folders.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    if (File.Exists(Path.Combine(folder, PluginManifest.FileName)))
                        Add(folder);
                }
            }

            return found;

            void Add(string folder)
            {
                var fullPath = Path.GetFullPath(folder);
                if (seen.Add(fullPath))
                    found.Add(Read(fullPath));
            }
        }

        /// <summary>Reads the plugin.json in <paramref name="folder"/>.</summary>
        public static PluginCandidate Read(string folder)
        {
            try
            {
                var manifest = PluginManifest.Parse(File.ReadAllText(Path.Combine(folder, PluginManifest.FileName)));
                return new PluginCandidate(folder, manifest);
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                return new PluginCandidate(folder, null, e.Message);
            }
        }

        /// <summary>The ids in the settings file's DisabledPlugins. A missing or unreadable file, or one without the
        /// field, turns nothing off; the settings service reports a broken file when it loads it.</summary>
        public static IReadOnlySet<string> ReadDisabledPlugins(string settingsFile)
        {
            // Ordinal, as Settings > Plugins writes and matches them
            var disabled = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                if (File.Exists(settingsFile) == false)
                    return disabled;

                using var document = JsonDocument.Parse(File.ReadAllText(settingsFile), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    return disabled;

                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (string.Equals(property.Name, nameof(Shared.Core.Settings.ApplicationSettings.DisabledPlugins), StringComparison.OrdinalIgnoreCase) == false)
                        continue;
                    if (property.Value.ValueKind != JsonValueKind.Array)
                        continue;

                    foreach (var item in property.Value.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(item.GetString()) == false)
                            disabled.Add(item.GetString()!);
                    }
                }
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
            {
                Logging.CreateStatic(typeof(PluginDiscovery)).Here().Warning($"Couldn't read the disabled plugins from {settingsFile}, so every plugin found loads: {e.Message}");
            }

            return disabled;
        }
    }
}
