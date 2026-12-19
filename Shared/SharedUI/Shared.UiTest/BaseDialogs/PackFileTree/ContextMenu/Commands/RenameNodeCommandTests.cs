using System.IO;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;
using Test.TestingUtility.TestUtility;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    [TestFixture]
    internal class RenameNodeCommandTests : ContextMenuCommandTestBase
    {
        [Test]
        public void ShouldAdd_ReturnsTrueForFile()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var node = TreeNodeHelper.FindNode(viewModel, container, "rootfolder\\file.txt");

            var command = new RenameNodeCommand(_packFileService, _history, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.ShouldAdd(node), Is.True);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var node = TreeNodeHelper.FindNode(viewModel, container, "rootfolder\\file.txt");

            var command = new RenameNodeCommand(_packFileService, _history, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.IsEnabled(node), Is.True);
        }



        [Test]
        public void Execute_RenamesFile()
        {
            // Arrange
            AddPackFiles(true, "gamefile", "root", []);
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file0.txt", "rootfolder\\file1.txt"]);

            var viewModel = PackFileBrowser();
            var node = TreeNodeHelper.FindNode(viewModel, container, "rootfolder\\file0.txt");
           
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowTextInputDialog("PackFileTree.RenameFile", node.Name)).Returns(new TextInputDialogResult(true, "renamed.txt"));

            // Act
            var command = new RenameNodeCommand(_packFileService, _history, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);

            command.Execute();

            // Assert
            Assert.That(node.Name, Is.EqualTo("renamed.txt"));
            var packfile = container.FindFile("rootfolder\\renamed.txt");
            Assert.That(packfile, Is.Not.Null);
            Assert.That(node.UnsavedChanged, Is.EqualTo(true));

            _history.Undo();
            Assert.That(node.Name, Is.EqualTo("file0.txt"));
            Assert.That(container.FindFile("rootfolder\\file0.txt"), Is.SameAs(packfile));
        }

        [Test]
        public void Execute_RenamesDirectory()
        {
            // Arrange
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["myfolder\\file0.txt", "myfolder\\file1.txt"]);

            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();
            var dirNode = root.Children.First(x => x.NodeType == NodeType.Directory);

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowTextInputDialog("PackFileTree.RenameFolder", dirNode.Name)).Returns(new TextInputDialogResult(true, "renamed_folder"));

            // Act
            var command = new RenameNodeCommand(_packFileService, _history, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(dirNode);

            command.Execute();

            // Assert
            Assert.That(dirNode.Name, Is.EqualTo("renamed_folder"));
            Assert.That(dirNode.UnsavedChanged, Is.True);
            Assert.That(root.UnsavedChanges.HasChanges, Is.True);
            var file0 = container.FindFile("renamed_folder\\file0.txt");
            var file1 = container.FindFile("renamed_folder\\file1.txt");
            Assert.That(file0, Is.Not.Null);
            Assert.That(file1, Is.Not.Null);

            _history.Undo();
            Assert.That(dirNode.Name, Is.EqualTo("myfolder"));
            Assert.That(container.FindFile("myfolder\\file0.txt"), Is.SameAs(file0));
        }

        [TestCase("folder\\a.txt", "b.txt")]
        [TestCase("folder", "other")]
        [TestCase("folder", "file.txt")]
        public void ANameThatIsTaken_IsRefused(string path, string newName)
        {
            string[] files = ["folder\\a.txt", "folder\\b.txt", "other\\c.txt", "file.txt"];
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", files);
            var before = files.ToDictionary(x => x, container.FindFile);
            var node = TreeNodeHelper.FindNode(PackFileBrowser(), container, path);
            var oldName = node.Name;
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, newName));

            var command = new RenameNodeCommand(_packFileService, _history, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);
            command.Execute();

            dialogs.Verify(x => x.ShowDialogBox("PackFileTree.NameTaken", It.IsAny<string>()), Times.Once);
            Assert.That(node.Name, Is.EqualTo(oldName));
            Assert.That(_history.CanUndo, Is.False);
            foreach (var file in files)
                Assert.That(container.FindFile(file), Is.SameAs(before[file]), file);
        }

        [TestCase("folder\\a.txt", "other\\a.txt", "PackFileTree.NewFile.InvalidName")]
        [TestCase("folder\\a.txt", "..\\a.txt", "PackFileTree.NewFile.InvalidName")]
        [TestCase("folder\\a.txt", "a:b.txt", "PackFileTree.NewFile.InvalidName")]
        [TestCase("folder", "..", "Dialog.FolderName.Invalid")]
        [TestCase("folder", "other/new", "Dialog.FolderName.Invalid")]
        public void ANameThatIsNotOnlyAName_IsRefused(string path, string newName, string messageKey)
        {
            string[] files = ["folder\\a.txt", "other\\b.txt"];
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", files);
            var node = TreeNodeHelper.FindNode(PackFileBrowser(), container, path);
            var oldName = node.Name;
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, newName));

            var command = new RenameNodeCommand(_packFileService, _history, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);
            command.Execute();

            dialogs.Verify(x => x.ShowDialogBox(messageKey, It.IsAny<string>()), Times.Once);
            Assert.That(node.Name, Is.EqualTo(oldName));
            Assert.That(_history.CanUndo, Is.False);
            Assert.That(container.GetAllFiles().Keys, Is.EquivalentTo(files));
        }

        // The project file isn't in the tree, but its name is in use
        [TestCase(true)]
        [TestCase(false)]
        public void OnlyTheNameOfTheProjectsOwnFile_IsTaken(bool isOwnFile)
        {
            using var folder = new TemporaryProjectFolder();
            using var project = folder.Open();
            _packFileService.AddContainer(project);
            _packFileService.AddFilesToPack(project, [new NewPackFileEntry("", PackFile.CreateFromASCII("a.txt", "a"))]);
            var node = TreeNodeHelper.FindNode(PackFileBrowser(), project, "a.txt");
            var newName = isOwnFile ? Path.GetFileName(folder.SettingsPath) : "other.aeproj";
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, newName));

            var command = new RenameNodeCommand(_packFileService, _history, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);
            command.Execute();

            dialogs.Verify(x => x.ShowDialogBox("PackFileTree.NameTaken", It.IsAny<string>()), isOwnFile ? Times.Once : Times.Never);
            Assert.That(node.Name, Is.EqualTo(isOwnFile ? "a.txt" : "other.aeproj"));
        }
    }
}
