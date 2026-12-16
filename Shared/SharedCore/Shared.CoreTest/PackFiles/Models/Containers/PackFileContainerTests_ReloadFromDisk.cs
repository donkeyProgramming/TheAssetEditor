using Moq;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.TestUtility;
using static Shared.CoreTest.PackFiles.Models.Containers.PackFileContainerTests_SaveSafety;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    // A pack open in AE that another program (RPFM) then saves
    [TestFixture]
    internal class PackFileContainerTests_ReloadFromDisk
    {
        private string _dir = null!;
        private string _packPath = null!;
        private int _saves;

        [SetUp]
        public void Setup()
        {
            _dir = Path.Combine(Path.GetTempPath(), "PackReload_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _packPath = Path.Combine(_dir, "mymod.pack");
            WritePack(("a.txt", "A"), ("b.txt", "B"), ("c.txt", "C"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
        }

        // Stands in for RPFM saving the pack: a whole new file at the same path
        private void WritePack(params (string Name, string Content)[] files)
        {
            var writer = PackFileServiceTestHelper.CreatePackFile("mymod", _packPath);
            foreach (var (name, content) in files)
                writer.AddOrUpdateFile(@"folder\" + name, PackFile.CreateFromASCII(name, content));
            PackFileServiceTestHelper.SavePack(writer, _packPath);
            // Each save gets a distinct write time, however fast the test runs
            File.SetLastWriteTimeUtc(_packPath, DateTime.UtcNow.AddMinutes(++_saves));
        }

        [Test]
        public void ReloadFromDisk_TakesTheNewVersion_KeepsUnsavedAeEditsOnTop()
        {
            var pack = PackFileServiceTestHelper.LoadPack(_packPath);
            var fileB = pack.FindFile(@"folder\b.txt")!;
            pack.SaveFileData(pack.FindFile(@"folder\a.txt")!, System.Text.Encoding.ASCII.GetBytes("AE EDIT"));
            pack.AddFiles([new NewPackFileEntry("folder", PackFile.CreateFromASCII("new.txt", "AE NEW"))]);

            WritePack(("a.txt", "A2"), ("b.txt", "B2"), ("d.txt", "D"));
            Assert.That(pack.HasChangedOnDisk(), Is.True);

            var kept = pack.ReloadFromDisk(pack.PackFileSettings.Game);

            Assert.That(pack.HasChangedOnDisk(), Is.False);
            Assert.That(ReadText(pack, @"folder\a.txt"), Is.EqualTo("AE EDIT"));
            Assert.That(ReadText(pack, @"folder\b.txt"), Is.EqualTo("B2"));
            Assert.That(pack.FindFile(@"folder\b.txt"), Is.SameAs(fileB));
            Assert.That(pack.FindFile(@"folder\c.txt"), Is.Null);
            Assert.That(ReadText(pack, @"folder\d.txt"), Is.EqualTo("D"));
            Assert.That(ReadText(pack, @"folder\new.txt"), Is.EqualTo("AE NEW"));
            Assert.That(kept.Select(x => x.Name), Is.EquivalentTo(new[] { "a.txt", "new.txt" }));
        }

        [Test]
        public void ReloadFromDisk_ThenSave_WritesTheNewVersionWithAeEdits()
        {
            var pack = PackFileServiceTestHelper.LoadPack(_packPath);
            pack.SaveFileData(pack.FindFile(@"folder\a.txt")!, System.Text.Encoding.ASCII.GetBytes("AE EDIT"));
            WritePack(("a.txt", "A2"), ("b.txt", "B2"), ("d.txt", "D"));

            pack.ReloadFromDisk(pack.PackFileSettings.Game);
            PackFileServiceTestHelper.SavePack(pack, _packPath);

            var saved = PackFileServiceTestHelper.LoadPack(_packPath);
            Assert.That(saved.GetAllFiles().Keys, Is.EquivalentTo(new[] { @"folder\a.txt", @"folder\b.txt", @"folder\d.txt" }));
            Assert.That(ReadText(saved, @"folder\a.txt"), Is.EqualTo("AE EDIT"));
            Assert.That(ReadText(saved, @"folder\b.txt"), Is.EqualTo("B2"));
        }

        [Test]
        public void PackFileService_Reload_PublishesReloadedWithTheKeptEdits()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = PackFileServiceTestHelper.Create(eventHub.Object, enforceGameFilesMustBeLoaded: false);
            var pack = PackFileServiceTestHelper.LoadPack(_packPath);
            pfs.AddContainer(pack);
            var edited = pack.FindFile(@"folder\a.txt")!;
            pack.SaveFileData(edited, System.Text.Encoding.ASCII.GetBytes("AE EDIT"));
            Assert.That(pfs.HasUnsavedChanges(pack), Is.True);

            WritePack(("a.txt", "A2"));
            Assert.That(pfs.HasChangedOnDisk(pack), Is.True);

            pfs.ReloadPackContainer(pack);

            Assert.That(pfs.HasChangedOnDisk(pack), Is.False);
            eventHub.Verify(x => x.PublishGlobalEvent(It.Is<PackFileContainerReloadedEvent>(e => e.Container == pack && e.UnsavedFiles.Single() == edited)), Times.Once);
        }

        [Test]
        public void HasUnsavedChanges_AfterDeleteOrRename_IsTrueUntilSaved()
        {
            var pfs = PackFileServiceTestHelper.Create(null, enforceGameFilesMustBeLoaded: false);
            var pack = PackFileServiceTestHelper.LoadPack(_packPath);
            pfs.AddContainer(pack);
            Assert.That(pfs.HasUnsavedChanges(pack), Is.False);

            pack.DeleteFile(pack.FindFile(@"folder\a.txt")!);
            Assert.That(pfs.HasUnsavedChanges(pack), Is.True);
            PackFileServiceTestHelper.SavePack(pack, _packPath);
            Assert.That(pfs.HasUnsavedChanges(pack), Is.False);

            pack.RenameFile(pack.FindFile(@"folder\b.txt")!, "renamed.txt");
            Assert.That(pfs.HasUnsavedChanges(pack), Is.True);
            File.SetLastWriteTimeUtc(_packPath, DateTime.UtcNow.AddMinutes(++_saves));
            pack.ReloadFromDisk(pack.PackFileSettings.Game);
            Assert.That(pfs.HasUnsavedChanges(pack), Is.False);
        }

        [Test]
        public void HasUnsavedChanges_AfterReload_IsFalseOnceTheKeptEditsAreGone()
        {
            var pack = PackFileServiceTestHelper.LoadPack(_packPath);
            pack.SaveFileData(pack.FindFile(@"folder\a.txt")!, System.Text.Encoding.ASCII.GetBytes("AE EDIT"));
            pack.AddFiles([new NewPackFileEntry("folder", PackFile.CreateFromASCII("new.txt", "AE NEW"))]);
            WritePack(("b.txt", "B2"));

            pack.ReloadFromDisk(pack.PackFileSettings.Game);
            Assert.That(pack.GetChangedPaths(), Is.EquivalentTo(new[] { @"folder\a.txt", @"folder\new.txt" }));

            pack.DeleteFile(pack.FindFile(@"folder\a.txt")!);
            pack.DeleteFile(pack.FindFile(@"folder\new.txt")!);
            Assert.That(pack.HasUnsavedChanges(), Is.False, "the new version doesn't have them either");

            pack.DeleteFile(pack.FindFile(@"folder\b.txt")!);
            Assert.That(pack.HasUnsavedChanges(), Is.True);
        }

        [Test]
        public void HasUnsavedChanges_AfterSave_IsFalse()
        {
            var pfs = PackFileServiceTestHelper.Create(null, enforceGameFilesMustBeLoaded: false);
            var pack = PackFileServiceTestHelper.LoadPack(_packPath);
            pfs.AddContainer(pack);
            pack.SaveFileData(pack.FindFile(@"folder\a.txt")!, System.Text.Encoding.ASCII.GetBytes("AE EDIT"));

            PackFileServiceTestHelper.SavePack(pack, _packPath);

            Assert.That(pfs.HasUnsavedChanges(pack), Is.False);
        }
    }
}
