using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using Shared.Core.Misc;

namespace AssetEditor.Hosting.Plugins
{
    /// <param name="Plugins">The downloaded list, otherwise the last one that was downloaded, otherwise empty.</param>
    /// <param name="Error">Why the list couldn't be downloaded; null if it was.</param>
    /// <param name="SavedAt">When an earlier list was downloaded; null if this one was, or there's none.</param>
    public sealed record PluginListResult(IReadOnlyList<ListedPlugin> Plugins, string? Error = null, DateTime? SavedAt = null);

    /// <summary>A release to download, and the plugin it's of.</summary>
    public sealed record PluginDownload(ListedPlugin Plugin, ListedRelease Release);

    /// <summary>Downloads the online plugin list, and plugins from it.</summary>
    /// <param name="cacheFile">Keeps the last list, for when the download fails.</param>
    public sealed class PluginListService(PluginInstaller installer, HttpClient client, string cacheFile)
    {
        // Every released AssetEditor reads this address, so the list can't move
        public const string ListUrl = "https://theasseteditorgroup.github.io/TheAssetEditor-Plugins/plugins.json";

        // Between two reads, not for the whole download
        static readonly TimeSpan s_stallTimeout = TimeSpan.FromSeconds(60);

        readonly ILogger _logger = Logging.Create<PluginListService>();

        /// <summary>Where the last downloaded list is kept. Startup reads it for the plugins that were withdrawn.</summary>
        public static string DefaultCacheFile => Path.Combine(DirectoryHelper.CacheDirectory, "plugins.json");

        public static PluginListService CreateDefault(PluginInstaller installer)
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AssetEditor");
            return new PluginListService(installer, client, DefaultCacheFile);
        }

        public async Task<PluginListResult> GetListAsync()
        {
            string error;
            try
            {
                var json = await client.GetStringAsync(ListUrl);
                var plugins = PluginList.Parse(json);
                SaveCopy(json);
                return new PluginListResult(plugins);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidDataException)
            {
                _logger.Here().Warning($"Couldn't download the plugin list: {e.Message}");
                error = e.Message;
            }

            try
            {
                if (File.Exists(cacheFile))
                    return new PluginListResult(PluginList.Parse(await File.ReadAllTextAsync(cacheFile)), error, File.GetLastWriteTime(cacheFile));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                _logger.Here().Warning($"Couldn't read the saved plugin list: {e.Message}");
            }
            return new PluginListResult([], error);
        }

        void SaveCopy(string json)
        {
            try
            {
                DirectoryHelper.EnsureFileFolderCreated(cacheFile);
                File.WriteAllText(cacheFile, json);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _logger.Here().Warning($"Couldn't save the plugin list: {e.Message}");
            }
        }

        /// <summary>What installing <paramref name="plugin"/> downloads: its release, and one of each plugin that it needs,
        /// directly or not, and that isn't there yet.</summary>
        /// <param name="isPresent">Whether the plugin with an id is built in, installed, or about to be.</param>
        /// <exception cref="PluginInstallException">One of them isn't listed, or has no release for this AssetEditor.</exception>
        public static IReadOnlyList<PluginDownload> FindDownloads(ListedPlugin plugin, IReadOnlyList<ListedPlugin> list, Func<string, bool> isPresent, Version assetEditorVersion)
        {
            var downloads = new List<PluginDownload>();
            Add(plugin);
            return downloads;

            void Add(ListedPlugin next)
            {
                if (downloads.Any(x => x.Plugin == next))
                    return;
                if (next.Revoked != null)
                    throw new PluginInstallException($"{next.Name} was withdrawn from the plugin list: {next.Revoked}");

                var release = next.ChooseRelease(assetEditorVersion)
                    ?? throw new PluginInstallException($"{next.Name} has no version for AssetEditor {assetEditorVersion}");
                downloads.Add(new PluginDownload(next, release));
                foreach (var id in release.DependsOn.Where(x => isPresent(x) == false))
                {
                    Add(list.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase))
                        ?? throw new PluginInstallException($"{next.Name} needs the plugin '{id}', which isn't in the list"));
                }
            }
        }

        /// <summary>Downloads the plugins, checks them against the list, and stages them for the next start: all of them, or
        /// none if one fails.</summary>
        /// <exception cref="PluginInstallException"/>
        public async Task InstallAsync(IReadOnlyList<PluginDownload> downloads)
        {
            var unpacked = new List<UnpackedPlugin>();
            var staged = new List<string>();
            try
            {
                foreach (var download in downloads)
                    unpacked.Add(await DownloadAsync(download));

                foreach (var plugin in unpacked)
                {
                    installer.Stage(plugin);
                    staged.Add(plugin.Manifest.Id);
                }
            }
            catch
            {
                unpacked.ForEach(installer.Discard);
                staged.ForEach(installer.Cancel);
                throw;
            }
        }

        async Task<UnpackedPlugin> DownloadAsync(PluginDownload download)
        {
            var (plugin, release) = download;
            try
            {
                using var zip = await DownloadZipAsync(release);
                var unpacked = await Task.Run(() => installer.Unpack(zip));
                if (unpacked.Manifest.Id == plugin.Id && PluginList.ParseVersion(unpacked.Manifest.Version) == release.Version)
                    return unpacked;

                installer.Discard(unpacked);
                throw new PluginInstallException($"The download has {unpacked.Manifest.Id} {unpacked.Manifest.Version} in it, not {plugin.Id} {release.Version}");
            }
            catch (Exception e) when (e is PluginInstallException or HttpRequestException or IOException or OperationCanceledException)
            {
                _logger.Here().Error($"Couldn't install {plugin.Id} {release.Version} from {release.DownloadUrl}: {e.Message}");
                throw new PluginInstallException($"{plugin.Name}: {e.Message}", e);
            }
        }

        async Task<MemoryStream> DownloadZipAsync(ListedRelease release)
        {
            using var response = await client.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            using var stalled = new CancellationTokenSource(s_stallTimeout);
            await using var source = await response.Content.ReadAsStreamAsync(stalled.Token);
            var zip = new MemoryStream();
            var buffer = new byte[81920];
            int count;
            // A file that's too long is the wrong one, so there's no point in reading the rest of it
            while (zip.Length <= release.Size && (count = await source.ReadAsync(buffer, stalled.Token)) != 0)
            {
                zip.Write(buffer, 0, count);
                stalled.CancelAfter(s_stallTimeout);
            }

            zip.Position = 0;
            if (zip.Length != release.Size || string.Equals(Convert.ToHexString(SHA256.HashData(zip)), release.Sha256, StringComparison.OrdinalIgnoreCase) == false)
                throw new PluginInstallException("The download isn't the file that was listed. Its author may have replaced it, or it was damaged on the way.");

            zip.Position = 0;
            return zip;
        }
    }
}
