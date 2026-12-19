using Shared.Core.PackFiles.Utility;

namespace Shared.CoreTest.Services
{
    public class PackExportAnalysisTests
    {
        [Test]
        public void Extensions_KeepRealDoubleExtensionsAndDropTemporaryNames()
        {
            var paths = new[]
            {
                @"data\a.variantmesh.xml", @"data\b.variantmesh.xml", @"data\c.variantmesh.xml",
                @"data\d.xml",
                @"sound\a.129239s.wav", @"sound\b.99s.wav", @"sound\c.wav", @"sound\d.temp.wav",
                @"readme",
            };

            var analysis = PackExportAnalysis.Analyse(paths);

            Assert.That(analysis.Extensions.Select(x => x.Name), Is.EquivalentTo(new[] { ".variantmesh.xml", ".xml", ".wav", PackExportAnalysis.NoExtension }));
            Assert.That(analysis.Extensions.Single(x => x.Name == ".wav").FileCount, Is.EqualTo(4));
            Assert.That(analysis.Extensions.Single(x => x.Name == ".variantmesh.xml").FileCount, Is.EqualTo(3));
        }

        [Test]
        public void RootFolders_FilesInPackRootGetEmptyName()
        {
            var analysis = PackExportAnalysis.Analyse([@"data\a.txt", @"data\sub\b.txt", @"ui\c.txt", "d.txt"]);

            Assert.That(analysis.RootFolders.Select(x => (x.Name, x.FileCount)), Is.EquivalentTo(new[] { ("", 1), ("data", 2), ("ui", 1) }));
        }

        [Test]
        public void CountFiles_OnlyCountsCheckedFoldersAndExtensions()
        {
            var analysis = PackExportAnalysis.Analyse([@"data\a.wav", @"data\b.xml", @"ui\c.wav"]);

            Assert.That(analysis.CountFiles(new HashSet<string> { "data", "ui" }, new HashSet<string> { ".wav", ".xml" }), Is.EqualTo(3));
            Assert.That(analysis.CountFiles(new HashSet<string> { "data" }, new HashSet<string> { ".wav" }), Is.EqualTo(1));
            Assert.That(analysis.CountFiles(new HashSet<string>(), new HashSet<string> { ".wav" }), Is.EqualTo(0));
        }

        [Test]
        public void Filter_MatchesFolderAndExtension()
        {
            var analysis = PackExportAnalysis.Analyse([@"data\a.wav", @"data\b.xml", @"ui\c.wav"]);
            var filter = new PackExportFilter(analysis, ["data"], [".wav"]);

            Assert.That(filter.Includes(@"data\a.wav"), Is.True);
            Assert.That(filter.Includes(@"data\b.xml"), Is.False);
            Assert.That(filter.Includes(@"ui\c.wav"), Is.False);
        }
    }
}
