using System.Text.Json;
using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Shared.CoreTest.PackFiles.Utility
{
    // Which file makes a folder a project, what is in it, and what a project does with it
    internal class AssetEditorProjectFileServiceTests
    {
        private string _parent = null!;
        private string _folder = null!;
        private AssetEditorProjectFileService _service = null!;

        [SetUp]
        public void Setup()
        {
            _parent = Path.Combine(Path.GetTempPath(), "ProjectFile_" + Guid.NewGuid().ToString("N"));
            _folder = Directory.CreateDirectory(Path.Combine(_parent, "my mod v1.2")).FullName;
            _service = new AssetEditorProjectFileService(new FileSystemAccess());
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_parent, true);

        private SystemFolderContainer Open(string fileName = "my mod v1.2.aeproj") => new(Path.Combine(_folder, fileName), Game.Warhammer3, new FileSystemAccess());

        private string Write(string name, string text = "{}")
        {
            var path = Path.Combine(_folder, name);
            File.WriteAllText(path, text);
            return path;
        }

        private string[] FileNames() => Directory.GetFiles(_folder).Select(x => Path.GetFileName(x)).Order().ToArray();

        private static JsonElement ReadJson(string path) => JsonDocument.Parse(File.ReadAllText(path)).RootElement;

        [TestCase("my_mod.aeproj", true)]
        [TestCase("MY_MOD.AEPROJ", true)]
        [TestCase("AEProject.json", true)]
        [TestCase(@"sub\my_mod.aeproj", false)]
        [TestCase("sub/aeproject.json", false)]
        [TestCase("songs.aproj", false)]
        [TestCase("project_ignore.json", false)]
        public void HasProjectFileName(string path, bool expected) => Assert.That(AssetEditorProjectFile.HasProjectFileName(path), Is.EqualTo(expected));

        [TestCase(@"c:\mods\my_mod", @"c:\mods\my_mod\my_mod.aeproj")]
        [TestCase(@"c:\mods\my_mod\", @"c:\mods\my_mod\my_mod.aeproj")]
        [TestCase(@"d:\", @"d:\project.aeproj")]
        public void TheDefaultProjectFile_IsNamedAfterItsFolder(string folder, string expected) => Assert.That(AssetEditorProjectFileService.GetDefaultPath(folder), Is.EqualTo(expected));

        [Test]
        public void Save_WritesEveryPropertyInOrder_AndLoadReadsThemBack()
        {
            var path = Path.Combine(_folder, "named.aeproj");
            _service.Save(path, new AssetEditorProjectFile
            {
                Game = Game.Warhammer3,
                OutputPath = Path.Combine(_parent, "named.pack"),
                EnablePackFileCorruptionDetection = true,
                PackFileType = PackFileCAType.MOVIE,
                Dependencies = ["first.pack"],
                PackIgnoredPaths = [@"Folder/NOTES.txt", @"folder\notes.txt", ""],
                ProjectExcludedPaths = [".git", "work"]
            });

            var json = ReadJson(path);
            Assert.That(json.EnumerateObject().Select(x => x.Name), Is.EqualTo(new[]
            {
                "Version", "Game", "PackFileType", "OutputPath", "EnablePackFileCorruptionDetection", "Dependencies", "PackIgnoredPaths", "ProjectExcludedPaths"
            }));
            Assert.That(json.GetProperty("Version").GetInt32(), Is.EqualTo(1));
            Assert.That(json.GetProperty("Game").GetString(), Is.EqualTo("Warhammer3"));
            Assert.That(json.GetProperty("OutputPath").GetString(), Is.EqualTo(Path.Combine(_parent, "named.pack")));

            var loaded = _service.Load(path);
            Assert.That(loaded.Game, Is.EqualTo(Game.Warhammer3));
            Assert.That(loaded.OutputPath, Is.EqualTo(Path.Combine(_parent, "named.pack")));
            Assert.That(loaded.EnablePackFileCorruptionDetection, Is.True);
            Assert.That(loaded.PackFileType, Is.EqualTo(PackFileCAType.MOVIE));
            Assert.That(loaded.Dependencies, Is.EqualTo(new[] { "first.pack" }));
            Assert.That(loaded.PackIgnoredPaths, Is.EqualTo(new[] { @"folder\notes.txt" }));
            Assert.That(loaded.ProjectExcludedPaths, Is.EqualTo(new[] { ".git", "work" }));
        }

        [Test]
        public void AMovedProject_StillBuildsWhereItDid()
        {
            string? outputPath;
            using (var original = Open())
                outputPath = original.ProjectFile.OutputPath;
            var moved = Path.Combine(Directory.CreateDirectory(Path.Combine(_parent, "elsewhere")).FullName, "renamed folder");
            Directory.Move(_folder, moved);

            using var project = new SystemFolderContainer(Path.Combine(moved, "my mod v1.2.aeproj"), Game.Warhammer3, new FileSystemAccess());

            Assert.That(project.ProjectFile.OutputPath, Is.Not.Null.And.EqualTo(outputPath));
            Assert.That(project.Name, Is.EqualTo("my mod v1.2"));
        }

        [TestCase("{}")]
        [TestCase("""{ "OutputPath": null, "Dependencies": null, "PackIgnoredPaths": null }""")]
        public void Load_WithMissingOrNullSettings_UsesTheDefaults(string text)
        {
            var loaded = _service.Load(Write("named.aeproj", text));

            Assert.That(loaded.Game, Is.EqualTo(Game.Unknown));
            Assert.That(loaded.OutputPath, Is.Null);
            Assert.That(loaded.PackFileType, Is.EqualTo(PackFileCAType.MOD));
            Assert.That(loaded.Dependencies, Is.Empty);
            Assert.That(loaded.PackIgnoredPaths, Is.Empty);
            Assert.That(loaded.ProjectExcludedPaths, Is.EqualTo(new[] { ".git" }));
        }

        // Even when the rest can't be read
        [Test]
        public void AProjectFromANewerVersion_IsRefusedAndLeftAsItIs()
        {
            const string Text = """{ "Version": 2, "Game": { "Name": "Warhammer3" } }""";
            var path = Write("named.aeproj", Text);

            Assert.That(() => Open("named.aeproj"), Throws.TypeOf<NewerProjectFileException>().With.Property("Path").EqualTo(path));
            Assert.That(File.ReadAllText(path), Is.EqualTo(Text));
        }

        [Test]
        public void AFolder_IsNotTakenForAProjectFile() => Assert.That(() => new SystemFolderContainer(_folder, Game.Warhammer3, new FileSystemAccess()), Throws.ArgumentException);

        [TestCase("not json")]
        [TestCase("null")]
        [TestCase("[]")]
        public void ADamagedProjectFile_IsRefusedAndLeftAsItIs(string text)
        {
            var path = Write("named.aeproj", text);

            Assert.That(() => Open("named.aeproj"), Throws.InvalidOperationException);
            Assert.That(File.ReadAllText(path), Is.EqualTo(text));
        }

        [Test]
        public void AFolderWithoutAProjectFile_GetsOneNamedAfterIt_WhichIsNotOneOfItsFiles()
        {
            using var project = Open();

            Assert.That(FileNames(), Is.EqualTo(new[] { "my mod v1.2.aeproj" }));
            Assert.That(project.Name, Is.EqualTo("my mod v1.2"));
            Assert.That(project.GetFileCount(), Is.Zero);
            Assert.That(project.ProjectFile.PackIgnoredPaths, Is.Empty);
        }

        [Test]
        public void AProject_IsNamedAfterItsFile_WhateverItsFolderIsCalled()
        {
            Write("named.aeproj", """{ "OutputPath": "c:\\out\\named.pack" }""");

            using var project = Open("named.aeproj");

            Assert.That(project.Name, Is.EqualTo("named"));
            Assert.That(project.ProjectFile.OutputPath, Is.EqualTo(@"c:\out\named.pack"));
            Assert.That(FileNames(), Is.EqualTo(new[] { "named.aeproj" }));
        }

        [Test]
        public void UpdatingAnOldProject_KeepsItsSettingsAndItsOldFile()
        {
            var oldPath = Write("aeproject.json", JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["SaveLocationPath"] = Path.Combine(_parent, "old.pack"),
                ["Game"] = "Warhammer3",
                ["EnablePackFileCorruptionDetection"] = true,
                ["IgnoredFilesWhenSerializing"] = new[] { "aeproject.json", "notes.txt" },
                ["ExcludedPaths"] = new[] { ".git", "work" },
                ["PackFileType"] = "MOVIE",
                ["DependantFiles"] = new[] { "first.pack" }
            }));

            var oldText = File.ReadAllText(oldPath);

            var newPath = _service.Update(oldPath);

            Assert.That(newPath, Is.EqualTo(Path.Combine(_folder, "my mod v1.2.aeproj")));
            Assert.That(FileNames(), Is.EqualTo(new[] { "aeproject.json", "my mod v1.2.aeproj" }));
            Assert.That(File.ReadAllText(oldPath), Is.EqualTo(oldText), "older versions can still open it");
            Assert.That(ReadJson(Path.Combine(_folder, "my mod v1.2.aeproj")).EnumerateObject().Count(), Is.EqualTo(8), "none of the old names are kept");
            using var project = Open();
            Assert.That(project.Name, Is.EqualTo("my mod v1.2"));
            Assert.That(project.ProjectFile.OutputPath, Is.EqualTo(Path.Combine(_parent, "old.pack")));
            Assert.That(project.ProjectFile.Game, Is.EqualTo(Game.Warhammer3));
            Assert.That(project.ProjectFile.EnablePackFileCorruptionDetection, Is.True);
            Assert.That(project.ProjectFile.PackIgnoredPaths, Is.EqualTo(new[] { "notes.txt" }));
            Assert.That(project.ProjectFile.ProjectExcludedPaths, Is.EqualTo(new[] { ".git", "work" }));
            Assert.That(project.ProjectFile.PackFileType, Is.EqualTo(PackFileCAType.MOVIE));
            Assert.That(project.ProjectFile.Dependencies, Is.EqualTo(new[] { "first.pack" }));
            Assert.That(project.GetAllFiles().Keys, Is.EqualTo(new[] { "aeproject.json" }), "the old file is one of the project's files");
        }

        // What the settings were called before SaveLocationPath and Game
        [TestCase("""{ "OutputPackFilePath": "c:\\out\\old.pack", "GameVersion": "Warhammer2" }""", Game.Warhammer2)]
        [TestCase("""{ "SaveLocationPath": "", "OutputPackFilePath": "c:\\out\\old.pack" }""", Game.Unknown)]
        [TestCase("""{ "SaveLocationPath": "c:\\out\\old.pack", "OutputPackFilePath": "c:\\older.pack", "GameVersion": null }""", Game.Unknown)]
        [TestCase("""{ "SaveLocationPath": "c:\\out\\old.pack", "Game": "Attila", "GameVersion": "Warhammer2" }""", Game.Attila)]
        public void UpdatingAnOldProject_ReadsItsEarlierNames(string text, Game expectedGame)
        {
            _service.Update(Write("aeproject.json", text));

            var updated = _service.Load(AssetEditorProjectFileService.GetDefaultPath(_folder));
            Assert.That(updated.OutputPath, Is.EqualTo(@"c:\out\old.pack"));
            Assert.That(updated.Game, Is.EqualTo(expectedGame));
        }

        [TestCase("not json")]
        [TestCase("""{ "Game": "NotAGame" }""")]
        public void UpdatingADamagedOldProject_ThrowsAndLeavesItAsItIs(string text)
        {
            var path = Write("aeproject.json", text);

            Assert.That(() => _service.Update(path), Throws.InstanceOf<JsonException>());

            Assert.That(FileNames(), Is.EqualTo(new[] { "aeproject.json" }));
            Assert.That(File.ReadAllText(path), Is.EqualTo(text));
        }

        // Such as by a full disk
        [Test]
        public void AnUpdateThatStopsHalfway_LeavesOnlyTheOldFile()
        {
            var oldPath = Write("aeproject.json");
            var fileSystem = new Mock<IFileSystemAccess>();
            fileSystem.Setup(x => x.FileReadAllBytes(oldPath)).Returns("{}"u8.ToArray());
            fileSystem.Setup(x => x.FileWriteAllBytes(It.IsAny<string>(), It.IsAny<byte[]>())).Callback((string path, byte[] bytes) =>
            {
                File.WriteAllBytes(path, bytes[..5]);
                throw new IOException("The disk is full");
            });
            fileSystem.Setup(x => x.FileDelete(It.IsAny<string>())).Callback((string path) => File.Delete(path));

            Assert.That(() => new AssetEditorProjectFileService(fileSystem.Object).Update(oldPath), Throws.InstanceOf<IOException>());

            Assert.That(FileNames(), Is.EqualTo(new[] { "aeproject.json" }));
        }

        [Test]
        public void AnOldProject_CannotBeOpenedUntilItIsUpdated()
        {
            Write("aeproject.json");

            Assert.That(() => Open("aeproject.json"), Throws.InvalidOperationException.With.Message.Contains("updated"));
            Assert.That(FileNames(), Is.EqualTo(new[] { "aeproject.json" }));
        }

        [TestCase("a.aeproj")]
        [TestCase("b.aeproj")]
        public void OfSeveralProjectFiles_TheOneItIsOpenedWithIsUsed_AndOtherProjectsAreOrdinaryFiles(string opened)
        {
            string[] names = ["a.aeproj", "b.aeproj", "aeproject.json"];
            foreach (var name in names)
                Write(name, $$"""{ "OutputPath": "c:\\out\\{{name}}.pack" }""");

            using var project = Open(opened);

            Assert.That(project.Name, Is.EqualTo(Path.GetFileNameWithoutExtension(opened)));
            Assert.That(project.ProjectFile.OutputPath, Is.EqualTo($@"c:\out\{opened}.pack"));
            Assert.That(project.GetAllFiles().Keys, Is.EquivalentTo(names.Where(x => x != opened)));
        }

        // It is another project's, which would lose its settings
        [Test]
        public void ADeletedProjectFile_IsMadeAgain_RatherThanWritingOverAnother()
        {
            var otherPath = Write("other.aeproj", "{}");
            using var project = Open();
            File.Delete(project.ProjectFilePath);

            project.SaveSettings();

            Assert.That(FileNames(), Is.EqualTo(new[] { "my mod v1.2.aeproj", "other.aeproj" }));
            Assert.That(File.ReadAllText(otherPath), Is.EqualTo("{}"));
        }

        [Test]
        public void AFileRenamedWhileTheProjectIsOpen_IsStillTheOneSavedTo()
        {
            using var project = Open();
            var newPath = Path.Combine(_folder, "renamed.aeproj");
            File.Move(AssetEditorProjectFileService.GetDefaultPath(_folder), newPath);

            project.ProjectFile.PackIgnoredPaths.Add("notes.txt");
            project.SaveSettings();

            Assert.That(project.ProjectFilePath, Is.EqualTo(newPath));
            Assert.That(FileNames(), Is.EqualTo(new[] { "renamed.aeproj" }));
            Assert.That(File.ReadAllText(newPath), Does.Contain("notes.txt"));
        }

        [Test]
        public void AFileRenamedWhileTheProjectIsOpen_DoesNotBecomeOneOfItsFiles()
        {
            var watcher = new Mock<IFileSystemWatcher>();
            using var project = new SystemFolderContainer(Path.Combine(_folder, "my_mod.aeproj"), Game.Warhammer3, new FileSystemAccess(), watcher.Object);
            var renamedCount = 0;
            project.Renamed += (_, _) => renamedCount++;
            File.Move(project.ProjectFilePath, Path.Combine(_folder, "renamed.aeproj"));
            Write("other.txt");

            watcher.Raise(x => x.Renamed += null, new RenamedEventArgs(WatcherChangeTypes.Renamed, _folder, "renamed.aeproj", "my_mod.aeproj"));
            watcher.Raise(x => x.Created += null, new FileSystemEventArgs(WatcherChangeTypes.Created, _folder, "other.txt"));
            project.ProcessPendingEvents(null);

            Assert.That(project.GetAllFiles().Keys, Is.EqualTo(new[] { "other.txt" }));
            Assert.That(Path.GetFileName(project.ProjectFilePath), Is.EqualTo("renamed.aeproj"));
            Assert.That(project.Name, Is.EqualTo("renamed"));
            Assert.That(renamedCount, Is.EqualTo(1));
        }

        // Such as by git going to a commit from before the project was updated
        [Test]
        public void AnOldFileThatReplacesTheProjectFileWhileItIsOpen_IsNotWrittenTo()
        {
            using var project = Open();
            File.Delete(AssetEditorProjectFileService.GetDefaultPath(_folder));
            var oldPath = Write("aeproject.json", "{}");

            project.SaveSettings();

            Assert.That(File.ReadAllText(oldPath), Is.EqualTo("{}"));
            Assert.That(FileNames(), Is.EqualTo(new[] { "aeproject.json", "my mod v1.2.aeproj" }));
        }
    }
}
