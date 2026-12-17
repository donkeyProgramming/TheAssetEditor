using AssetEditor.Services;
using Octokit;

namespace E2EVerification
{
    internal class VersionCheckerTests
    {
        static Release CreateRelease(string tagName, bool prerelease = false, bool draft = false) =>
            new("", "", "", "", 0, "", tagName, "master", tagName, "", draft, prerelease, DateTimeOffset.Now, null, null, "", "", []);

        static List<string> NewerTags(Version current, params Release[] newestFirst) =>
            VersionChecker.GetReleasesSinceCurrentVersion(newestFirst, current).Select(x => x.TagName).ToList();

        [Test]
        public void StableReleasesNewerThanCurrent_AreReturned()
        {
            var tags = NewerTags(new Version(0, 79), CreateRelease("v0.81"), CreateRelease("v0.80"), CreateRelease("v0.79"), CreateRelease("v0.78"));
            Assert.That(tags, Is.EqualTo(new[] { "v0.81", "v0.80" }));
        }

        [Test]
        public void PreReleaseNewest_DoesNotPrompt()
        {
            var tags = NewerTags(new Version(0, 80), CreateRelease("v0.81", prerelease: true), CreateRelease("v0.80"));
            Assert.That(tags, Is.Empty);
        }

        [Test]
        public void PreReleaseAndDraft_AreSkippedNotStoppedAt()
        {
            var tags = NewerTags(new Version(0, 79),
                CreateRelease("v0.82", draft: true),
                CreateRelease("v0.81", prerelease: true),
                CreateRelease("v0.80"),
                CreateRelease("v0.79"));
            Assert.That(tags, Is.EqualTo(new[] { "v0.80" }));
        }

        [Test]
        public void UnparseableTag_IsSkippedWithoutThrowing()
        {
            var tags = NewerTags(new Version(0, 79), CreateRelease("v0.81-beta1"), CreateRelease("v0.80"), CreateRelease("v0.79"));
            Assert.That(tags, Is.EqualTo(new[] { "v0.80" }));
        }

        [Test]
        public void PointReleaseOfCurrentVersion_IsNewer()
        {
            var tags = NewerTags(new Version(0, 80), CreateRelease("v0.80.1"), CreateRelease("v0.80"));
            Assert.That(tags, Is.EqualTo(new[] { "v0.80.1" }));
        }

        [TestCase("v0.81", null, false)]
        [TestCase("v0.81", "0.81", true)]
        [TestCase("v0.81", "0.82", true)]
        [TestCase("v0.82", "0.81", false)]
        [TestCase("v0.81.1", "0.81", false)]
        [TestCase("v0.81", "not a version", false)]
        public void SkippedVersion_HidesThatReleaseUntilANewerOne(string newestTag, string? skipped, bool isSkipped)
        {
            Assert.That(VersionChecker.IsSkipped(CreateRelease(newestTag), skipped), Is.EqualTo(isSkipped));
        }
    }
}
