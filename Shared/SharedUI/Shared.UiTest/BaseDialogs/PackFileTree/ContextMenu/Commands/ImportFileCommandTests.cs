using System.IO;
using Moq;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;
using Test.TestingUtility.TestUtility;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    [TestFixture]
    internal class ImportFileCommandTests : ContextMenuCommandTestBase
    {
        [Test]
        public void ShouldAdd_ReturnsTrueForDirectoryNode()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["dir\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();
            var dirNode = root.Children.First(x => x.NodeType == NodeType.Directory);

            var command = new ImportFileCommand(_packFileService, _history, new Mock<IStandardDialogs>().Object, new Mock<IFileSystemAccess>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.ShouldAdd(dirNode), Is.True);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            AddPackFiles(true, "gamefile", "root", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var command = new ImportFileCommand(_packFileService, _history, new Mock<IStandardDialogs>().Object, new Mock<IFileSystemAccess>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.IsEnabled(root), Is.True);
        }

        [Test]
        public void Execute_DialogCancelled_DoesNotImport()
        {
            // Arrange
            AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowSystemOpenFileDialog(It.IsAny<bool>(), It.IsAny<string>()))
                .Returns(new SystemOpenFileDialogResult(Result: false, FilePaths: []));
            var fileSystem = new Mock<IFileSystemAccess>();

            // Act
            var command = new ImportFileCommand(_packFileService, _history, dialogs.Object, fileSystem.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(root);

            command.Execute();

            // Assert
            fileSystem.Verify(x => x.FileReadAllBytes(It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void Execute_FileSelected_ImportsFile()
        {
            // Arrange
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\existing.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var fileBytes = new byte[] { 0x01, 0x02, 0x03 };
            var filePath = "C:\\test\\file.txt";

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowSystemOpenFileDialog(It.IsAny<bool>(), It.IsAny<string>()))
                .Returns(new SystemOpenFileDialogResult(Result: true, FilePaths: [filePath]));
            var fileSystem = new Mock<IFileSystemAccess>();
            fileSystem.Setup(x => x.FileReadAllBytes(filePath)).Returns(fileBytes);

            // Act
            var command = new ImportFileCommand(_packFileService, _history, dialogs.Object, fileSystem.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(root);

            command.Execute();

            // Assert
            fileSystem.Verify(x => x.FileReadAllBytes(filePath), Times.Once);
            var importedFile = container.FindFile("file.txt");
            Assert.That(importedFile, Is.Not.Null);
        }

        [Test]
        public void SeveralFiles_AreOneStepToUndo()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["folder\\existing.txt"]);
            var node = TreeNodeHelper.FindNode(PackFileBrowser(), container, "folder");
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowSystemOpenFileDialog(It.IsAny<bool>(), It.IsAny<string>())).Returns(new SystemOpenFileDialogResult(true, ["c:\\temp\\a.txt", "c:\\temp\\b.txt"]));
            var command = new ImportFileCommand(_packFileService, _history, dialogs.Object, new Mock<IFileSystemAccess>().Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);
            command.Execute();
            Assert.That(container.GetFileCount(), Is.EqualTo(3));

            _history.Undo();

            Assert.That(container.GetAllFiles().Keys, Is.EqualTo(new[] { "folder\\existing.txt" }));
            Assert.That(_history.CanUndo, Is.False);
        }

        [TestCase(ShowMessageBoxResult.Cancel, "content")]
        [TestCase(ShowMessageBoxResult.OK, "new")]
        public void AFileThePackAlreadyHas_IsReplacedOnlyWhenTheUserAgrees(ShowMessageBoxResult answer, string expected)
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["folder\\file.txt"]);
            var node = TreeNodeHelper.FindNode(PackFileBrowser(), container, "folder");
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowSystemOpenFileDialog(It.IsAny<bool>(), It.IsAny<string>())).Returns(new SystemOpenFileDialogResult(true, ["c:\\temp\\file.txt"]));
            dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(answer);
            var fileSystem = new Mock<IFileSystemAccess>();
            fileSystem.Setup(x => x.FileReadAllBytes(It.IsAny<string>())).Returns("new"u8.ToArray());

            var command = new ImportFileCommand(_packFileService, _history, dialogs.Object, fileSystem.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);
            command.Execute();

            Assert.That(System.Text.Encoding.UTF8.GetString(container.FindFile("folder\\file.txt")!.DataSource.ReadData()), Is.EqualTo(expected));

            _history.Undo();
            Assert.That(System.Text.Encoding.UTF8.GetString(container.FindFile("folder\\file.txt")!.DataSource.ReadData()), Is.EqualTo("content"));
        }

        [Test]
        public void OnlyAFileThatWouldReplaceTheProjectFile_IsLeftOut()
        {
            using var folder = new TemporaryProjectFolder();
            using var project = folder.Open();
            _packFileService.AddContainer(project);
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowSystemOpenFileDialog(It.IsAny<bool>(), It.IsAny<string>())).Returns(new SystemOpenFileDialogResult(true, ["c:\\temp\\" + Path.GetFileName(folder.SettingsPath), "c:\\temp\\other.aeproj"]));
            var fileSystem = new Mock<IFileSystemAccess>();
            fileSystem.Setup(x => x.FileReadAllBytes(It.IsAny<string>())).Returns("new"u8.ToArray());

            var command = new ImportFileCommand(_packFileService, _history, dialogs.Object, fileSystem.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(PackFileBrowser().Files.Single());
            command.Execute();

            Assert.That(project.GetAllFiles().Keys, Is.EqualTo(new[] { "other.aeproj" }));
            Assert.That(File.ReadAllText(folder.SettingsPath), Does.Not.Contain("new"));
            dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }
    }
}
