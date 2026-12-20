using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.TestUtility;
using Test.TestingUtility.Shared;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    // A pack being edited is a project in a temporary folder that saves build the pack from
    [TestFixture]
    internal class PackEditingContainerTests
    {
        private string _dir = null!;
        private string _packPath = null!;
        private PackEditingContainerFactory _factory = null!;
        private PackFileService _packFileService = null!;

        [SetUp]
        public void Setup()
        {
            _dir = Path.Combine(Path.GetTempPath(), "PackEditing_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            _packPath = Path.Combine(_dir, "mymod.pack");
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { [@"db\a.txt"] = "a1", [@"db\b.txt"] = "b1" });

            var fileSystem = new FileSystemAccess();
            _factory = new PackEditingContainerFactory(fileSystem, new PackExportService(fileSystem), new AssetEditorProjectFileService(fileSystem), PackFileServiceTestHelper.CreateSettings(), new FailingMessageDialogs(), new LocalizationManager())
            {
                Root = Path.Combine(_dir, "Temp")
            };
            _packFileService = PackFileServiceTestHelper.Create(enforceGameFilesMustBeLoaded: false);
        }

        [TearDown]
        public void TearDown()
        {
            _factory.Dispose();
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
        }

        private PackEditingContainer Open(string? path = null)
        {
            var pack = (PackEditingContainer)_factory.Open(PackOnDisk.Load(path ?? _packPath));
            _packFileService.AddContainer(pack, true);
            return pack;
        }

        private void Save(PackEditingContainer pack, string? path = null) => _packFileService.SavePackContainer(pack, path ?? pack.SystemFilePath!, false);

        private static Dictionary<string, string> ReadPack(string path) =>
            PackFileServiceTestHelper.LoadPack(path).GetAllFiles().ToDictionary(x => x.Key, x => System.Text.Encoding.ASCII.GetString(x.Value.DataSource.ReadData()));

        private static string Read(PackEditingContainer pack, string path) => System.Text.Encoding.ASCII.GetString(pack.FindFile(path)!.DataSource.ReadData());

        // A project tells a changed file by its size and write time, and a write straight after unpacking can have the same
        // time, so the edits change the size
        private void Edit(PackEditingContainer pack, string path, string content) =>
            _packFileService.SaveFile(pack.FindFile(path)!, System.Text.Encoding.ASCII.GetBytes(content));

        [Test]
        public void Open_IsThePack_WithItsFilesInTheFolder_Unchanged()
        {
            using var pack = Open();

            Assert.That(pack.SystemFilePath, Is.EqualTo(_packPath));
            Assert.That(pack.ContainerType, Is.EqualTo(PackFileContainerType.Normal));
            Assert.That(pack.Name, Is.EqualTo("mymod"));
            Assert.That(File.ReadAllText(Path.Combine(pack.FolderPath, @"db\a.txt")), Is.EqualTo("a1"));
            Assert.That(pack.GetAllFiles().Keys, Is.EquivalentTo(new[] { @"db\a.txt", @"db\b.txt" }));
            Assert.That(_packFileService.HasUnsavedChanges(pack), Is.False);
            Assert.That(_packFileService.HasChangedOnDisk(pack), Is.False);
        }

        [Test]
        public void Open_KeepsPackedProjectFiles_EvenOneWithThePacksName()
        {
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { ["other.aeproj"] = "{}", ["mymod.aeproj"] = "packed", ["aeproject.json"] = "{}" });

            using var pack = Open();

            Assert.That(pack.Name, Is.EqualTo("mymod"));
            Assert.That(pack.GetAllFiles().Keys, Is.EquivalentTo(new[] { "other.aeproj", "mymod.aeproj", "aeproject.json" }));
            Assert.That(Read(pack, "mymod.aeproj"), Is.EqualTo("packed"));
        }

        [Test]
        public void Save_WritesTheEdits_KeepsTypeAndDependencies_AddsNothing_KeepsNoBackup()
        {
            var original = PackFileServiceTestHelper.CreatePackFile("mymod", _packPath);
            original.Header.ByteMask = (int)PackFileCAType.MOVIE;
            original.Header.DependantFiles = ["needed.pack"];
            original.AddOrUpdateFile(@"db\a.txt", PackFile.CreateFromASCII("a.txt", "a1"));
            PackFileServiceTestHelper.SavePack(original, _packPath);
            using var pack = Open();
            Edit(pack, @"db\a.txt", "edited");
            Assert.That(_packFileService.HasUnsavedChanges(pack), Is.True);

            Save(pack);

            var saved = PackFileServiceTestHelper.LoadPack(_packPath);
            Assert.That(ReadPack(_packPath), Is.EquivalentTo(new Dictionary<string, string> { [@"db\a.txt"] = "edited" }));
            Assert.That(saved.Header.PackFileType, Is.EqualTo(PackFileCAType.MOVIE));
            Assert.That(saved.Header.DependantFiles, Is.EqualTo(new[] { "needed.pack" }));
            Assert.That(Directory.GetFileSystemEntries(_dir).Select(Path.GetFileName), Is.EquivalentTo(new[] { "mymod.pack", "Temp" }));
            Assert.That(_packFileService.HasUnsavedChanges(pack), Is.False);
            Assert.That(_packFileService.HasChangedOnDisk(pack), Is.False);
        }

        [Test]
        public void SaveAs_MovesThePackOnly_LaterSavesGoThere()
        {
            using var pack = Open();
            var folder = pack.FolderPath;
            var newPath = Path.Combine(_dir, "renamed.pack");

            Save(pack, newPath);
            Edit(pack, @"db\b.txt", "edited");
            Save(pack);

            Assert.That(pack.SystemFilePath, Is.EqualTo(newPath));
            Assert.That(pack.Name, Is.EqualTo("renamed"));
            Assert.That(pack.FolderPath, Is.EqualTo(folder));
            Assert.That(ReadPack(newPath)[@"db\b.txt"], Is.EqualTo("edited"));
            Assert.That(ReadPack(_packPath)[@"db\b.txt"], Is.EqualTo("b1"));
        }

        [Test]
        public void ChangedByAnotherProgram_IsNoticed_SavingOverItIsRefused_SaveAsIsNot()
        {
            using var pack = Open();
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { [@"db\a.txt"] = "theirs" });

            Assert.That(_packFileService.HasChangedOnDisk(pack), Is.True);
            Assert.That(() => Save(pack), Throws.InstanceOf<IOException>());
            Assert.That(ReadPack(_packPath)[@"db\a.txt"], Is.EqualTo("theirs"));

            var otherPath = Path.Combine(_dir, "other.pack");
            Save(pack, otherPath);
            Assert.That(ReadPack(otherPath)[@"db\a.txt"], Is.EqualTo("a1"));
        }

        [Test]
        public void Reload_KeepsUnsavedEditsAndRenames_BringsBackDeletedFiles_TakesTheRest()
        {
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { [@"db\a.txt"] = "a1", [@"db\b.txt"] = "b1", [@"db\c.txt"] = "c1", [@"db\gone.txt"] = "gone" });
            using var pack = Open();
            var fileB = pack.FindFile(@"db\b.txt")!;
            Edit(pack, @"db\a.txt", "mine");
            _packFileService.RenameFile(pack, pack.FindFile(@"db\c.txt")!, "renamed.txt");
            _packFileService.DeleteFile(pack, fileB);
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { [@"db\a.txt"] = "theirs", [@"db\b.txt"] = "b2", [@"db\c.txt"] = "c2", [@"db\new.txt"] = "new" });

            _packFileService.ReloadPackContainer(pack);

            Assert.That(pack.GetAllFiles().Keys, Is.EquivalentTo(new[] { @"db\a.txt", @"db\b.txt", @"db\c.txt", @"db\renamed.txt", @"db\new.txt" }));
            Assert.That(Read(pack, @"db\a.txt"), Is.EqualTo("mine"));
            Assert.That(Read(pack, @"db\renamed.txt"), Is.EqualTo("c1"));
            Assert.That(Read(pack, @"db\c.txt"), Is.EqualTo("c2"));
            Assert.That(Read(pack, @"db\b.txt"), Is.EqualTo("b2"));
            Assert.That(File.Exists(Path.Combine(pack.FolderPath, @"db\gone.txt")), Is.False);
            Assert.That(_packFileService.GetChangedPaths(pack), Is.EquivalentTo(new[] { @"db\a.txt", @"db\renamed.txt" }));
            Assert.That(_packFileService.HasChangedOnDisk(pack), Is.False);
        }

        [Test]
        public void Reload_KeepsTheSamePackFileForAPathStillThere()
        {
            using var pack = Open();
            var fileB = pack.FindFile(@"db\b.txt");
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { [@"db\a.txt"] = "a1", [@"db\b.txt"] = "b2" });

            _packFileService.ReloadPackContainer(pack);

            Assert.That(pack.FindFile(@"db\b.txt"), Is.SameAs(fileB));
            Assert.That(Read(pack, @"db\b.txt"), Is.EqualTo("b2"));
        }

        [Test]
        public void Reload_AFileWherePackHadAFolder_ReplacesTheFolder()
        {
            using var pack = Open();
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { ["db"] = "now a file" });

            _packFileService.ReloadPackContainer(pack);

            Assert.That(pack.GetAllFiles().Keys, Is.EquivalentTo(new[] { "db" }));
            Assert.That(File.ReadAllText(Path.Combine(pack.FolderPath, "db")), Is.EqualTo("now a file"));
        }

        [Test]
        public void New_HasNoFile_FirstSaveGivesItOne()
        {
            using var pack = _factory.CreateNew("mynewmod");
            _packFileService.AddContainer(pack);
            _packFileService.AddFilesToPack(pack, [new NewPackFileEntry("db", PackFile.CreateFromASCII("a.txt", "a"))]);
            var newPath = Path.Combine(_dir, "mynewmod.pack");

            Assert.That(pack.SystemFilePath, Is.Null);
            Assert.That(_packFileService.HasUnsavedChanges(pack), Is.True);
            Save(pack, newPath);

            Assert.That(pack.SystemFilePath, Is.EqualTo(newPath));
            Assert.That(ReadPack(newPath), Is.EquivalentTo(new Dictionary<string, string> { [@"db\a.txt"] = "a" }));
        }

        [Test]
        public void Closing_KeepsTheFolder_OpeningAgainCarriesOnInIt()
        {
            var pack = Open();
            var folder = pack.FolderPath;
            Edit(pack, @"db\a.txt", "saved");
            Save(pack);
            _packFileService.UnloadPackContainer(pack);

            using var reopened = Open();

            Assert.That(reopened.FolderPath, Is.EqualTo(folder));
            Assert.That(Read(reopened, @"db\a.txt"), Is.EqualTo("saved"));
            Assert.That(_packFileService.HasUnsavedChanges(reopened), Is.False);
        }

        [Test]
        public void Closing_WithUnsavedChanges_DeletesTheFolder()
        {
            var pack = Open();
            var folder = Path.GetDirectoryName(pack.FolderPath)!;
            Edit(pack, @"db\a.txt", "not saved");

            _packFileService.UnloadPackContainer(pack);

            Assert.That(Directory.Exists(folder), Is.False);
        }

        [Test]
        public void OpeningAgain_AfterAnotherProgramChangedThePack_UnpacksItAgain()
        {
            var pack = Open();
            var folder = Path.GetDirectoryName(pack.FolderPath)!;
            _packFileService.UnloadPackContainer(pack);
            PackOnDisk.Write(_packPath, new Dictionary<string, string> { [@"db\a.txt"] = "theirs" });

            using var reopened = Open();

            Assert.That(Path.GetDirectoryName(reopened.FolderPath), Is.Not.EqualTo(folder));
            Assert.That(Directory.Exists(folder), Is.False);
            Assert.That(reopened.GetAllFiles().Keys, Is.EquivalentTo(new[] { @"db\a.txt" }));
            Assert.That(Read(reopened, @"db\a.txt"), Is.EqualTo("theirs"));
        }

        [Test]
        public void OpeningAgain_ForAnotherGame_UnpacksItAgain()
        {
            var pack = Open();
            var folder = Path.GetDirectoryName(pack.FolderPath)!;
            var projectFilePath = pack.ProjectFilePath;
            _packFileService.UnloadPackContainer(pack);
            var projectFileService = new AssetEditorProjectFileService(new FileSystemAccess());
            var projectFile = projectFileService.Load(projectFilePath);
            projectFile.Game = Game.Troy;
            if (PackFileServiceTestHelper.PackGame.Game == Game.Troy)
                projectFile.Game = Game.Warhammer3;
            projectFileService.Save(projectFilePath, projectFile);

            using var reopened = Open();

            Assert.That(Path.GetDirectoryName(reopened.FolderPath), Is.Not.EqualTo(folder));
            Assert.That(Directory.Exists(folder), Is.False);
            Assert.That(Read(reopened, @"db\a.txt"), Is.EqualTo("a1"));
        }

        [Test]
        public void OpeningTheSavedAsPack_CarriesOnInTheSameFolder()
        {
            var pack = Open();
            var folder = pack.FolderPath;
            var newPath = Path.Combine(_dir, "renamed.pack");
            Save(pack, newPath);
            _packFileService.UnloadPackContainer(pack);

            using var reopened = Open(newPath);

            Assert.That(reopened.FolderPath, Is.EqualTo(folder));
            Assert.That(reopened.Name, Is.EqualTo("renamed"));
        }

        [Test]
        public void New_ClosedWithoutSaving_DeletesTheFolder()
        {
            var pack = _factory.CreateNew("mynewmod");
            _packFileService.AddContainer(pack);
            var folder = Path.GetDirectoryName(pack.FolderPath)!;

            _packFileService.UnloadPackContainer(pack);

            Assert.That(Directory.Exists(folder), Is.False);
        }

        [Test]
        public void AssetEditorClosing_KeepsTheFoldersOfSavedPacks_DeletesThoseWithUnsavedChanges()
        {
            var otherPath = Path.Combine(_dir, "other.pack");
            PackOnDisk.Write(otherPath, new Dictionary<string, string> { [@"db\c.txt"] = "c1" });
            var saved = Open();
            var unsaved = Open(otherPath);
            Edit(unsaved, @"db\c.txt", "not saved");
            var savedFolder = Path.GetDirectoryName(saved.FolderPath)!;
            var unsavedFolder = Path.GetDirectoryName(unsaved.FolderPath)!;

            _factory.Dispose();

            Assert.That(Directory.Exists(savedFolder), Is.True);
            Assert.That(PackEditingFolder.IsInUse(savedFolder), Is.False);
            Assert.That(Directory.Exists(unsavedFolder), Is.False);
        }
    }

    [TestFixture]
    internal class PackEditingFolderTests
    {
        private string _root = null!;

        [SetUp]
        public void Setup() => _root = Path.Combine(Path.GetTempPath(), "PackEditingFolders_" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        private string WritePack(string name)
        {
            Directory.CreateDirectory(_root);
            var path = Path.Combine(_root, name + ".pack");
            PackOnDisk.Write(path, new Dictionary<string, string> { ["a.txt"] = "a" });
            return path;
        }

        private PackEditingFolder CreateFor(string? packPath)
        {
            var folder = PackEditingFolder.Create(_root, "mymod", "mymod");
            File.WriteAllText(folder.ProjectFilePath, "{}");
            PackFileStamp? packStamp = null;
            if (packPath != null)
                packStamp = PackFileStamp.Read(packPath);
            folder.WriteRecord(packPath, packStamp);
            return folder;
        }

        private static string OuterFolder(PackEditingFolder folder) => Path.GetDirectoryName(folder.ProjectFolderPath)!;

        [Test]
        public void DeleteUnusable_LeavesTheFoldersInUse_AndThoseAPackCanCarryOnIn()
        {
            var packPath = WritePack("kept");
            using var inUse = CreateFor(null);
            var kept = CreateFor(packPath);
            kept.Dispose();
            var leftOver = Path.Combine(_root, "leftover", "crashed");
            Directory.CreateDirectory(leftOver);
            File.WriteAllText(Path.Combine(leftOver, "file.txt"), "x");

            PackEditingFolder.DeleteUnusable(_root);

            Assert.That(Directory.Exists(inUse.ProjectFolderPath), Is.True);
            Assert.That(Directory.Exists(kept.ProjectFolderPath), Is.True);
            Assert.That(Directory.Exists(Path.GetDirectoryName(leftOver)), Is.False);
            Assert.That(PackEditingFolder.IsInUse(OuterFolder(inUse)), Is.True);
        }

        [Test]
        public void DeleteUnusable_DeletesTheFoldersOfPacksChangedOrGone_AndOfNewPacks()
        {
            var changedPath = WritePack("changed");
            var gonePath = WritePack("gone");
            var folders = new[] { CreateFor(changedPath), CreateFor(gonePath), CreateFor(null) };
            foreach (var folder in folders)
                folder.Dispose();
            PackOnDisk.Write(changedPath, new Dictionary<string, string> { ["a.txt"] = "changed" });
            File.Delete(gonePath);

            PackEditingFolder.DeleteUnusable(_root);

            Assert.That(folders.Select(x => Directory.Exists(OuterFolder(x))), Is.All.False);
        }

        [Test]
        public void FindKept_FindsTheFolderOfAnUnchangedPack_UnlessItIsInUse()
        {
            var packPath = WritePack("mymod");
            var folder = CreateFor(packPath);

            Assert.That(PackEditingFolder.FindKept(_root, packPath, PackFileStamp.Read(packPath)!), Is.Null);

            folder.Dispose();
            using var found = PackEditingFolder.FindKept(_root, packPath, PackFileStamp.Read(packPath)!);

            Assert.That(found?.ProjectFilePath, Is.EqualTo(folder.ProjectFilePath));
            Assert.That(PackEditingFolder.IsInUse(OuterFolder(folder)), Is.True);
        }

        [Test]
        public void WriteRecord_WritesItIndented()
        {
            using var folder = CreateFor(WritePack("mymod"));

            var record = File.ReadAllLines(Path.Combine(OuterFolder(folder), "pack_editing.json"));

            Assert.That(record.Length, Is.GreaterThan(1));
            Assert.That(record[1], Does.StartWith("  \"PackPath\""));
        }

        [Test]
        public void Dispose_KeepsIt_SoItIsNoLongerInUse()
        {
            var folder = PackEditingFolder.Create(_root, "open", "open");

            folder.Dispose();

            Assert.That(Directory.Exists(folder.ProjectFolderPath), Is.True);
            Assert.That(PackEditingFolder.IsInUse(OuterFolder(folder)), Is.False);
        }

        [Test]
        public void Delete_DeletesIt()
        {
            var folder = PackEditingFolder.Create(_root, "open", "open");

            folder.Delete();

            Assert.That(Directory.Exists(OuterFolder(folder)), Is.False);
        }
    }
}
