using System.IO;
using Moq;
using Shared.Core.Games;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;
using Test.TestingUtility.TestUtility;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    [TestFixture]
    internal class DeleteNodeCommandTests : ContextMenuCommandTestBase
    {
        [Test]
        public void ShouldAdd_ReturnsTrueForFile()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var node = TreeNodeHelper.FindNode(viewModel, container, "rootfolder\\file.txt");

            var command = new DeleteNodeCommand(_packFileService, _history, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.ShouldAdd(node), Is.True);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var node = TreeNodeHelper.FindNode(viewModel, container, "rootfolder\\file.txt");

            var command = new DeleteNodeCommand(_packFileService, _history, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.IsEnabled(node), Is.True);
        }

        [Test]
        public void AProjectFolderThatCannotBeRecycledShowsAnErrorWithoutRetrying()
        {
            var container = CreateContainer();
            Mock.Get(container).SetupGet(x => x.ContainerType).Returns(PackFileContainerType.SystemFolder);
            var node = CreateNodePath(CreateRoot(container), "models", NodeType.Directory);
            CreateNodePath(node, "empty", NodeType.Directory);
            var service = CreatePackFileService(container);
            service.Setup(x => x.DeleteFolder(container, "models")).Throws(new IOException("locked"));
            var dialogs = new Mock<IStandardDialogs>();
            var command = new DeleteNodeCommand(service.Object, _history, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);

            command.Execute();

            service.Verify(x => x.DeleteFolder(container, It.IsAny<string>()), Times.Once);
            dialogs.Verify(x => x.ShowDialogBox("PackFileTree.RecycleFailed", "Dialog.ErrorTitle"), Times.Once);
            Assert.That(_history.CanUndo, Is.False);
        }

        [Test]
        public void Execute_DeletesFileWithoutAsking()
        {
            // Arrange
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var node = TreeNodeHelper.FindNode(viewModel, container, "rootfolder\\file.txt");

            var dialogs = new Mock<IStandardDialogs>();

            // Act
            var command = new DeleteNodeCommand(_packFileService, _history, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);

            command.Execute();

            // Assert
            var packFile = container.FindFile("rootfolder\\file.txt");
            Assert.That(packFile, Is.Null);
            Assert.That(_history.CanUndo, Is.True);
            dialogs.VerifyNoOtherCalls();
        }

        [Test]
        public void Execute_DeletesDirectoryWithoutAsking()
        {
            // Arrange
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["myfolder\\file1.txt", "myfolder\\file2.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();
            var dirNode = root.Children.First(x => x.NodeType == NodeType.Directory);

            var dialogs = new Mock<IStandardDialogs>();

            // Act
            var command = new DeleteNodeCommand(_packFileService, _history, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(dirNode);

            command.Execute();

            // Assert
            Assert.That(container.FindFile("myfolder\\file1.txt"), Is.Null);
            Assert.That(container.FindFile("myfolder\\file2.txt"), Is.Null);
            Assert.That(_history.CanUndo, Is.True);
            dialogs.VerifyNoOtherCalls();
        }

        [Test]
        public void Undo_BringsBackEmptySubfolders()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["myfolder\\file1.txt"]);
            var viewModel = PackFileBrowser();
            _packFileService.CreateFolder(container, "myfolder\\outer");
            _packFileService.CreateFolder(container, "myfolder\\outer\\inner");
            var command = new DeleteNodeCommand(_packFileService, _history, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(TreeNodeHelper.FindNode(viewModel, container, "myfolder"));

            command.Execute();
            Assert.That(viewModel.Files.First().Children, Is.Empty);

            _history.Undo();
            Assert.That(TreeNodeHelper.FindNode(viewModel, container, "myfolder\\outer\\inner"), Is.Not.Null);
            Assert.That(TreeNodeHelper.FindNode(viewModel, container, "myfolder\\file1.txt"), Is.Not.Null);
            Assert.That(_history.CanUndo, Is.False);

            _history.Redo();
            Assert.That(viewModel.Files.First().Children, Is.Empty);
        }
    }
}
