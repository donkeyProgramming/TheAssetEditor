using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Octokit;
using Shared.Core.Services;

namespace AssetEditor.Services
{
    public class VersionChecker
    {
        private static readonly ILogger s_logger = Logging.Create<VersionChecker>();

        private const string GitHubOwner = "donkeyProgramming";
        private const string GitHubRepository = "TheAssetEditor";

        public static async Task<List<Release>?> GetNewerReleases()
        {
            var releases = await GetReleasesAsync();
            if (releases == null || releases.Count == 0)
                return null;

            var currentVersion = ApplicationVersion.GetCurrent();
            var newerReleases = GetReleasesSinceCurrentVersion(releases, currentVersion);
            if (newerReleases.Count > 0)
                return newerReleases;

            return null;
        }

        private static async Task<IReadOnlyList<Release>?> GetReleasesAsync()
        {
            try
            {
                var gitHubClient = new GitHubClient(new ProductHeaderValue("AssetEditor"));
                var releases = await gitHubClient.Repository.Release.GetAll(GitHubOwner, GitHubRepository);
                return releases.Count > 0 ? releases : null;
            }
            catch (ApiException exception)
            {
                s_logger.Information($"Unable to retrieve latest release from GitHub: {exception.Message}");
                return null;
            }
        }

        private static List<Release> GetReleasesSinceCurrentVersion(IReadOnlyList<Release> releases, Version currentVersion)
        {
            var newerReleases = new List<Release>();
            foreach (var release in releases)
            {
                var releaseVersion = ParseReleaseVersion(release.TagName);
                if (releaseVersion > currentVersion)
                    newerReleases.Add(release);
                else
                    break;
            }
            return newerReleases;
        }

        public static Version ParseReleaseVersion(string tagName)
        {
            var cleanedVersion = tagName.Trim().TrimStart('v', 'V');
            return new Version(cleanedVersion);
        }
    }
}
