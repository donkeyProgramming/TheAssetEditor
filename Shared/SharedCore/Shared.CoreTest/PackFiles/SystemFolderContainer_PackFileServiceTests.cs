using Moq;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles
{
    [TestFixture]
    internal class SystemFolderContainer_PackFileServiceTests
    {
        private string _tempDir = null!;
        private Mock<IGlobalEventHub> _eventHub = null!;
        private Mock<IMessageDialogs> _messageDialogs = null!;
        private Mock<IFileSystemAccess> _fileSystemAccess = null!;
        private Mock<IFileSystemWatcher> _mockWatcher = null!;
        private PackFileService _pfs = null!;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "SysFolderPFS_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            // Seed a file
            var seedPath = Path.Combine(_tempDir, "data", "file.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(seedPath)!);
            File.WriteAllText(seedPath, "hello");

            _fileSystemAccess = new Mock<IFileSystemAccess>();
            _fileSystemAccess.Setup(x => x.FileReadAllBytes(It.IsAny<string>())).Returns((string path) => File.ReadAllBytes(path));
            _fileSystemAccess.Setup(x => x.DirectoryExists(It.IsAny<string>()))
                .Returns((string p) => Directory.Exists(p));
            _fileSystemAccess.Setup(x => x.DirectoryGetFiles(_tempDir, "*.*", SearchOption.AllDirectories))
                .Returns([seedPath]);
            _fileSystemAccess.Setup(x => x.DirectoryCreateDirectory(It.IsAny<string>()))
                .Callback((string p) => Directory.CreateDirectory(p));
            _fileSystemAccess.Setup(x => x.FileWriteAllBytes(It.IsAny<string>(), It.IsAny<byte[]>()))
                .Callback((string p, byte[] d) => { Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, d); });
            _fileSystemAccess.Setup(x => x.FileExists(It.IsAny<string>()))
                .Returns((string p) => File.Exists(p));
            _fileSystemAccess.Setup(x => x.MoveToRecycleBin(It.IsAny<string>()))
                .Returns((string p) => { var recycledPath = p + ".recycled"; File.Move(p, recycledPath); return new RecycledItem(recycledPath, p); });
            _fileSystemAccess.Setup(x => x.RestoreFromRecycleBin(It.IsAny<RecycledItem>()))
                .Callback((RecycledItem item) => File.Move(item.Path, item.OriginalPath));
            _fileSystemAccess.Setup(x => x.FileMove(It.IsAny<string>(), It.IsAny<string>()))
                .Callback((string s, string d) => { Directory.CreateDirectory(Path.GetDirectoryName(d)!); File.Move(s, d); });
            _fileSystemAccess.Setup(x => x.DirectoryMove(It.IsAny<string>(), It.IsAny<string>()))
                .Callback((string s, string d) => Directory.Move(s, d));

            _mockWatcher = new Mock<IFileSystemWatcher>();
            _eventHub = new Mock<IGlobalEventHub>();

            _messageDialogs = new Mock<IMessageDialogs>();
            _pfs = PackFileServiceTestHelper.Create(_eventHub.Object, enforceGameFilesMustBeLoaded: false, messageDialogs: _messageDialogs.Object);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
        }

        private SystemFolderContainer CreateContainer()
        {
            return PackFileServiceTestHelper.OpenProject(_tempDir, _fileSystemAccess.Object, _mockWatcher.Object);
        }

        [Test]
        public void AddContainer_SystemFolder_RegistersSuccessfully()
        {
            var container = CreateContainer();

            var result = _pfs.AddContainer(container);

            Assert.That(result, Is.Not.Null);
            Assert.That(_pfs.GetAllPackfileContainers(), Does.Contain(container));
            _eventHub.Verify(x => x.PublishGlobalEvent(It.Is<PackFileContainerAddedEvent>(e => e.Container == container)), Times.Once);
        }

        [Test]
        public void AddContainer_DuplicateFolderPath_Rejected()
        {
            var container1 = CreateContainer();
            _pfs.AddContainer(container1);

            var container2 = CreateContainer();
            var result = _pfs.AddContainer(container2);

            Assert.That(result, Is.Null);
            Assert.That(_pfs.GetAllPackfileContainers().Count, Is.EqualTo(1));
            _messageDialogs.Verify(x => x.ShowDialogBox(It.Is<string>(m => m.Contains("already loaded")), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void UnloadContainer_DisposesWatcher()
        {
            var container = CreateContainer();
            _pfs.AddContainer(container);

            _pfs.UnloadPackContainer(container);

            _mockWatcher.VerifySet(w => w.EnableRaisingEvents = false);
            _mockWatcher.Verify(w => w.Dispose(), Times.Once);
            Assert.That(_pfs.GetAllPackfileContainers(), Does.Not.Contain(container));
        }

        [Test]
        public void SetEditablePack_SystemFolder_Works()
        {
            var container = CreateContainer();
            _pfs.AddContainer(container);

            _pfs.SetEditablePack(container);

            Assert.That(_pfs.GetEditablePack(), Is.EqualTo(container));
        }

        [Test]
        public void GetProjects_ReturnsWritableProjectsOnly()
        {
            var project = CreateContainer();
            _pfs.AddContainer(project);
            _pfs.AddContainer(PackFileServiceTestHelper.CreatePackFile("Pack", "pack.pack"));

            Assert.That(_pfs.GetProjects(), Is.EqualTo(new[] { project }));

            project.IsReadOnly = true;

            Assert.That(_pfs.GetProjects(), Is.Empty);
        }

        [Test]
        public void AddFilesToPack_SystemFolder_WritesThrough()
        {
            var container = CreateContainer();
            _pfs.AddContainer(container);

            var newFile = new PackFile("added.txt", new MemorySource("new content"u8.ToArray()));
            var entries = new List<NewPackFileEntry> { new("newdir", newFile) };

            _pfs.AddFilesToPack(container, entries);

            Assert.That(container.ContainsFile(@"newdir\added.txt"), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempDir, "newdir", "added.txt")), Is.True);
        }

        [Test]
        public void DeleteFile_SystemFolder_DeletesFromDisk()
        {
            var container = CreateContainer();
            _pfs.AddContainer(container);
            var file = container.FindFile(@"data\file.txt");
            Assert.That(file, Is.Not.Null);

            _pfs.DeleteFile(container, file!);

            Assert.That(container.ContainsFile(@"data\file.txt"), Is.False);
            Assert.That(File.Exists(Path.Combine(_tempDir, "data", "file.txt")), Is.False);
        }

        [Test]
        public void SavePackContainer_SystemFolder_GeneratesPackFile()
        {
            var container = CreateContainer();
            _pfs.AddContainer(container);

            var outputPath = Path.Combine(_tempDir, "output.pack");

            _pfs.SavePackContainer(container, outputPath, false);

            Assert.That(File.Exists(outputPath), Is.True);
            // Container should remain active
            Assert.That(container.GetFileCount(), Is.EqualTo(1));
        }

        [Test]
        public void FindFile_AcrossContainers_FindsInSystemFolder()
        {
            var container = CreateContainer();
            _pfs.AddContainer(container);

            var result = _pfs.FindFile(@"data\file.txt");

            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Name, Is.EqualTo("file.txt"));
        }

        [Test]
        public void AFileThatCantBeDeleted_StaysInTheProject_AndIsNotReportedGone()
        {
            var container = CreateContainer();
            _pfs.AddContainer(container);
            _fileSystemAccess.Setup(x => x.MoveToRecycleBin(It.IsAny<string>())).Throws(new IOException("locked"));
            _fileSystemAccess.Setup(x => x.FileMove(It.IsAny<string>(), It.IsAny<string>())).Throws(new IOException("locked"));
            var file = container.FindFile(@"data\file.txt")!;

            Assert.Throws<IOException>(() => _pfs.DeleteFile(container, file));
            Assert.Throws<IOException>(() => _pfs.DeleteFolder(container, "data"));
            Assert.That(File.ReadAllText(Path.Combine(_tempDir, "data", "file.txt")), Is.EqualTo("hello"));
            Assert.Throws<IOException>(() => _pfs.MoveFile(container, file, "other"));

            Assert.That(container.FindFile(@"data\file.txt"), Is.SameAs(file));
            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerFilesRemovedEvent>()), Times.Never);
            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerFolderRemovedEvent>()), Times.Never);
        }

        // A project with data\file.txt and other\file.txt
        private SystemFolderContainer CreateContainerWithTwoFilesOfTheSameName()
        {
            var otherPath = Path.Combine(_tempDir, "other", "file.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(otherPath)!);
            File.WriteAllText(otherPath, "other");
            _fileSystemAccess.Setup(x => x.DirectoryGetFiles(_tempDir, "*.*", SearchOption.AllDirectories))
                .Returns([Path.Combine(_tempDir, "data", "file.txt"), otherPath]);
            var container = CreateContainer();
            _pfs.AddContainer(container);
            return container;
        }

        [Test]
        public void MovingOverAFile_WhenToldTo_ReplacesIt()
        {
            var container = CreateContainerWithTwoFilesOfTheSameName();
            var file = container.FindFile(@"data\file.txt")!;
            var replaced = container.FindFile(@"other\file.txt")!;

            _pfs.MoveFile(container, file, "other", replaceFile: true);

            Assert.That(container.FindFile(@"other\file.txt"), Is.SameAs(file));
            Assert.That(container.FindFile(@"data\file.txt"), Is.Null);
            Assert.That(File.ReadAllText(Path.Combine(_tempDir, "other", "file.txt")), Is.EqualTo("hello"));
            _fileSystemAccess.Verify(x => x.MoveToRecycleBin(Path.Combine(_tempDir, "other", "file.txt")), Times.Once);
            _eventHub.Verify(x => x.PublishGlobalEvent(It.Is<PackFileContainerFilesAddedEvent>(e => e.ReplacedFiles[replaced] == file)), Times.Once);
        }

        [Test]
        public void MovingOverAFile_WhenTheMoveFails_KeepsBoth()
        {
            var container = CreateContainerWithTwoFilesOfTheSameName();
            _fileSystemAccess.Setup(x => x.FileMove(It.IsAny<string>(), It.IsAny<string>())).Throws(new IOException("locked"));
            var file = container.FindFile(@"data\file.txt")!;
            var target = container.FindFile(@"other\file.txt")!;

            Assert.Throws<IOException>(() => _pfs.MoveFile(container, file, "other", replaceFile: true));

            Assert.That(container.FindFile(@"data\file.txt"), Is.SameAs(file));
            Assert.That(container.FindFile(@"other\file.txt"), Is.SameAs(target));
            Assert.That(File.ReadAllText(Path.Combine(_tempDir, "other", "file.txt")), Is.EqualTo("other"));
            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerFilesRemovedEvent>()), Times.Never);
        }

        [Test]
        public void MovingOntoAFolderOfTheSameName_IsRefusedEvenWhenToldToReplace()
        {
            var inFolderPath = Path.Combine(_tempDir, "other", "file.txt", "inner.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(inFolderPath)!);
            File.WriteAllText(inFolderPath, "inner");
            _fileSystemAccess.Setup(x => x.DirectoryGetFiles(_tempDir, "*.*", SearchOption.AllDirectories))
                .Returns([Path.Combine(_tempDir, "data", "file.txt"), inFolderPath]);
            var container = CreateContainer();
            _pfs.AddContainer(container);
            var file = container.FindFile(@"data\file.txt")!;

            Assert.Throws<PackPathTakenException>(() => _pfs.MoveFile(container, file, "other", replaceFile: true));
            Assert.That(container.FindFile(@"data\file.txt"), Is.SameAs(file));
        }

        // It isn't in the file tree, so replacing it would go unseen
        [Test]
        public void ReplacingTheProjectFile_IsRefused()
        {
            using var container = CreateContainer();
            _pfs.AddContainer(container);
            var settings = File.ReadAllText(container.ProjectFilePath);
            var fileName = Path.GetFileName(container.ProjectFilePath);
            PackFile NewFile(string name) => new(name, new MemorySource([1]));
            _pfs.AddFilesToPack(container, [new NewPackFileEntry("", NewFile("root.txt")), new NewPackFileEntry("other_project", NewFile(fileName))]);

            Assert.Throws<PackPathTakenException>(() => _pfs.AddFilesToPack(container, [new NewPackFileEntry("", NewFile("first.txt")), new NewPackFileEntry("", NewFile(fileName.ToUpper()))]));
            Assert.Throws<PackPathTakenException>(() => _pfs.RenameFile(container, container.FindFile("root.txt")!, fileName));
            Assert.Throws<PackPathTakenException>(() => _pfs.MoveFile(container, container.FindFile("other_project\\" + fileName)!, ""));

            Assert.That(File.ReadAllText(container.ProjectFilePath), Is.EqualTo(settings));
            Assert.That(container.GetFileCount(), Is.EqualTo(3));
        }

        [TestCase("..", "out.txt")]
        [TestCase(@"data\..\..", "out.txt")]
        [TestCase("", @"..\out.txt")]
        [TestCase(@"data\..", "in.txt")]
        [TestCase("data.", "in.txt")]
        [TestCase("data", "in:hidden.txt")]
        public void AddingFiles_WithOneWindowsWouldPutElsewhere_AddsAndReplacesNone(string folder, string name)
        {
            using var container = CreateContainer();
            _pfs.AddContainer(container);
            var existing = container.FindFile(@"data\file.txt");
            PackFile NewFile(string fileName) => new(fileName, new MemorySource([1]));

            // Recorded, as from the File Explorer, so that a file being replaced is recycled first
            using (_pfs.RecordChanges())
                Assert.Throws<InvalidProjectPathException>(() => _pfs.AddFilesToPack(container, [new("", NewFile("first.txt")), new("data", NewFile("file.txt")), new(folder, NewFile(name))]));

            AssertNothingChanged(container, existing!);
            _fileSystemAccess.Verify(x => x.MoveToRecycleBin(It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void RenamingOrMoving_ToWhereWindowsWouldPutItElsewhere_IsRefused()
        {
            using var container = CreateContainer();
            _pfs.AddContainer(container);
            var file = container.FindFile(@"data\file.txt")!;

            Assert.Throws<InvalidProjectPathException>(() => _pfs.RenameFile(container, file, @"..\..\out.txt"));
            Assert.Throws<InvalidProjectPathException>(() => _pfs.RenameFile(container, file, @"..\in.txt"));
            Assert.Throws<InvalidProjectPathException>(() => _pfs.MoveFile(container, file, ".."));
            Assert.Throws<InvalidProjectPathException>(() => _pfs.RenameDirectory(container, "data", @"..\out"));
            Assert.Throws<InvalidProjectPathException>(() => _pfs.CreateFolder(container, ".."));

            Assert.That(file.Name, Is.EqualTo("file.txt"));
            AssertNothingChanged(container, file);
            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerFolderAddedEvent>()), Times.Never);
        }

        private void AssertNothingChanged(SystemFolderContainer container, PackFile file)
        {
            Assert.That(container.GetAllFiles(), Is.EqualTo(new Dictionary<string, PackFile> { [@"data\file.txt"] = file }));
            Assert.That(Directory.GetFiles(_tempDir, "*.txt", SearchOption.AllDirectories), Is.EqualTo(new[] { Path.Combine(_tempDir, "data", "file.txt") }));
            Assert.That(File.ReadAllText(Path.Combine(_tempDir, "data", "file.txt")), Is.EqualTo("hello"));
            Assert.That(File.Exists(Path.Combine(_tempDir, "..", "out.txt")), Is.False);
        }

        // Some of Warhammer I's own files have such paths
        [Test]
        public void APath_StartingWithABackslash_IsCopiedIntoTheProject()
        {
            using var container = CreateContainer();
            _pfs.AddContainer(container);
            var source = PackFileContainer.CreatePackFile("source", container.PackFileSettings.Game);
            source.AddOrUpdateFile(@"\font\a.ttf", PackFile.CreateFromASCII("a.ttf", "font"));

            _pfs.CopyFileFromOtherPackFile(source, @"\font\a.ttf", container);

            Assert.That(File.ReadAllText(Path.Combine(_tempDir, "font", "a.ttf")), Is.EqualTo("font"));
            Assert.That(container.ContainsFile(@"font\a.ttf"), Is.True);
        }

        [Test]
        public void AnotherProjectFile_IsLikeAnyOtherFile()
        {
            using var container = CreateContainer();
            _pfs.AddContainer(container);
            var projectFilePath = container.ProjectFilePath;

            _pfs.AddFilesToPack(container, [new NewPackFileEntry("", new PackFile("other.aeproj", new MemorySource([1])))]);
            _pfs.RenameFile(container, container.FindFile("other.aeproj")!, "renamed.aeproj");

            Assert.That(container.GetAllFiles().Keys, Is.EquivalentTo(new[] { "data\\file.txt", "renamed.aeproj" }));
            Assert.That(container.ProjectFilePath, Is.EqualTo(projectFilePath));
        }
    }
}
