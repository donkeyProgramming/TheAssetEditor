using System.IO;
using System.Text.Json;

namespace AssetEditor.Hosting.Plugins
{
    /// <summary>One release of a plugin in the online list.</summary>
    /// <param name="AssetEditorVersion">The AssetEditor version it was built against.</param>
    /// <param name="DependsOn">Ids of the plugins it needs.</param>
    /// <param name="Size">The zip's size in bytes.</param>
    /// <param name="Sha256">The zip's hash, in hex.</param>
    public sealed record ListedRelease(Version Version, Version AssetEditorVersion, IReadOnlyList<string> DependsOn, string Published, Uri DownloadUrl, long Size, string Sha256);

    /// <summary>A plugin in the online list.</summary>
    /// <param name="Repo">Its author's repository, where its source and help are.</param>
    /// <param name="Releases">Newest version first. There's always at least one, unless the plugin is
    /// <see cref="Revoked"/>.</param>
    /// <param name="Revoked">Why the list's maintainers withdrew the whole plugin; null if they didn't. AssetEditor
    /// doesn't offer it, and doesn't load a copy the user installed.</param>
    /// <param name="RevokedVersions">Versions that were withdrawn, and why. They're not in <see cref="Releases"/>.</param>
    public sealed record ListedPlugin(string Id, string Name, string Author, string Description, Uri Repo, IReadOnlyList<ListedRelease> Releases,
        string? Revoked = null, IReadOnlyDictionary<Version, string>? RevokedVersions = null)
    {
        public IReadOnlyDictionary<Version, string> RevokedVersions { get; init; } = RevokedVersions ?? new Dictionary<Version, string>();

        /// <summary>Why this version of the plugin was withdrawn, whole or just this version; null if it wasn't. A
        /// version that can't be read only counts if the whole plugin was withdrawn.</summary>
        public string? RevokedReason(string? version)
        {
            if (Revoked != null)
                return Revoked;
            return PluginList.ParseVersion(version) is { } parsed && RevokedVersions.TryGetValue(parsed, out var reason) ? reason : null;
        }

        /// <summary>The release to offer to this AssetEditor: the newest built for it, otherwise the newest built for an
        /// older one. Never one built for a newer AssetEditor, so null if those are all there are.</summary>
        public ListedRelease? ChooseRelease(Version assetEditorVersion) =>
            Releases.FirstOrDefault(x => x.AssetEditorVersion == assetEditorVersion)
            ?? Releases.FirstOrDefault(x => x.AssetEditorVersion < assetEditorVersion);
    }

    /// <summary>Reads plugins.json, which the TheAssetEditor-Plugins repository generates from the plugins' releases.</summary>
    public static class PluginList
    {
        const int SchemaVersion = 1;
        const long MaxZipBytes = 200 * 1024 * 1024;
        const int MaxReasonLength = 500;

        static readonly JsonSerializerOptions s_options = new(JsonSerializerDefaults.Web);

        sealed record Document(int SchemaVersion, List<JsonElement>? Plugins);
        sealed record PluginJson(string? Id, string? Name, string? Author, string? Description, string? Repo, List<ReleaseJson>? Releases,
        string? Revoked, Dictionary<string, string>? RevokedVersions);
        sealed record ReleaseJson(string? Version, string? AssetEditorVersion, List<string>? DependsOn, string? Published, string? DownloadUrl, long Size, string? Sha256);

        /// <summary>Plugins and releases with something missing or unusable are left out, so one bad entry doesn't hide the
        /// rest.</summary>
        /// <exception cref="InvalidDataException">It isn't a plugin list, or it's in a format from a later AssetEditor.</exception>
        public static IReadOnlyList<ListedPlugin> Parse(string json)
        {
            Document? document;
            try
            {
                document = JsonSerializer.Deserialize<Document>(json, s_options);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"The plugin list isn't valid: {e.Message}", e);
            }

            if (document?.SchemaVersion > SchemaVersion)
                throw new InvalidDataException("The plugin list needs a newer AssetEditor");
            if (document?.Plugins == null)
                throw new InvalidDataException("The plugin list isn't valid: it has no plugins field");

            return document.Plugins
                .Select(ReadPlugin)
                .OfType<ListedPlugin>()
                .DistinctBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static ListedPlugin? ReadPlugin(JsonElement element)
        {
            PluginJson? plugin;
            try
            {
                plugin = element.Deserialize<PluginJson>(s_options);
            }
            catch (JsonException)
            {
                return null;
            }

            if (plugin?.Id == null || PluginInstaller.IsValidId(plugin.Id) == false || string.IsNullOrWhiteSpace(plugin.Name) || ReadUrl(plugin.Repo) is not { } repo)
                return null;

            // The list leaves withdrawn versions out of the releases anyway
            var revokedVersions = new Dictionary<Version, string>();
            foreach (var (text, reason) in plugin.RevokedVersions ?? [])
            {
                if (ParseVersion(text) is { } version)
                    revokedVersions[version] = ReadReason(reason);
            }
            var revoked = plugin.Revoked == null ? null : ReadReason(plugin.Revoked);

            var releases = revoked != null ? [] : (plugin.Releases ?? [])
                .Select(ReadRelease)
                .OfType<ListedRelease>()
                .Where(x => revokedVersions.ContainsKey(x.Version) == false)
                .OrderByDescending(x => x.Version)
                .ToList();
            if (releases.Count == 0 && revoked == null && revokedVersions.Count == 0)
                return null;
            return new ListedPlugin(plugin.Id, plugin.Name, plugin.Author ?? "", plugin.Description ?? "", repo, releases, revoked, revokedVersions);
        }

        static ListedRelease? ReadRelease(ReleaseJson? release)
        {
            if (release == null || ParseVersion(release.Version) is not { } version || ParseVersion(release.AssetEditorVersion) is not { } assetEditorVersion)
                return null;
            if (ReadUrl(release.DownloadUrl) is not { } url || release.Size is <= 0 or > MaxZipBytes || release.Sha256 is not { Length: 64 })
                return null;
            return new ListedRelease(version, assetEditorVersion, release.DependsOn ?? [], release.Published ?? "", url, release.Size, release.Sha256);
        }

        // Shown to the user, so it's kept short. One that's blank still withdraws the plugin.
        static string ReadReason(string? reason)
        {
            var text = string.Join(' ', (reason ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (text.Length == 0)
                return "No reason was given.";
            return text.Length <= MaxReasonLength ? text : text[..MaxReasonLength] + "…";
        }

        // Only https, since the repo's address is opened in the browser and the zip's is downloaded
        static Uri? ReadUrl(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;

        /// <summary>A version with three parts, or four if the last isn't 0, so that 1.2 and 1.2.0 are the same. Null if the
        /// text isn't a version.</summary>
        public static Version? ParseVersion(string? text)
        {
            if (Version.TryParse(text, out var version) == false)
                return null;
            var build = Math.Max(version.Build, 0);
            return version.Revision > 0 ? new Version(version.Major, version.Minor, build, version.Revision) : new Version(version.Major, version.Minor, build);
        }
    }
}
