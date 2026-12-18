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

        // Releases come newest first. Pre-releases (betas), drafts and tags that aren't a plain version number are skipped
        // rather than ending the search, so none of them can trigger the update prompt or hide the stable releases after them.
        // Keep this in step with AssetEditorUpdater, which installs the newest stable release.
        // Builds up to and including 0.79 don't skip anything, so a pre-release on this repo still prompts those users.
        public static List<Release> GetReleasesSinceCurrentVersion(IReadOnlyList<Release> releases, Version currentVersion)
        {
            var newerReleases = new List<Release>();
            foreach (var release in releases)
            {
                if (!IsStableRelease(release, out var releaseVersion))
                    continue;

                if (releaseVersion > currentVersion)
                    newerReleases.Add(release);
                else
                    break;
            }
            return newerReleases;
        }

        private static bool IsStableRelease(Release release, out Version version)
        {
            version = new Version();
            if (release.Prerelease || release.Draft)
                return false;

            if (Version.TryParse(release.TagName.Trim().TrimStart('v', 'V'), out var parsed))
            {
                version = parsed;
                return true;
            }

            s_logger.Information($"Ignoring release '{release.TagName}': its tag isn't a version number.");
            return false;
        }

        /// <summary>Whether the user skipped this release, or a newer one, in the update window. A skipped version that
        /// can't be read skips nothing.</summary>
        public static bool IsSkipped(Release newestRelease, string? skippedVersion) =>
            Version.TryParse(skippedVersion, out var skipped) && ParseReleaseVersion(newestRelease.TagName) <= skipped;

        public static Version ParseReleaseVersion(string tagName)
        {
            var cleanedVersion = tagName.Trim().TrimStart('v', 'V');
            return new Version(cleanedVersion);
        }
    }
}
