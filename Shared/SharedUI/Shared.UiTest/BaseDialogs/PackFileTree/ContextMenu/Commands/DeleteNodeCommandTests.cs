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

            var command = new DeleteNodeCommand(_packFileService, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.ShouldAdd(node), Is.True);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var node = TreeNodeHelper.FindNode(viewModel, container, "rootfolder\\file.txt");

            var command = new DeleteNodeCommand(_packFileService, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.IsEnabled(node), Is.True);
        }

        [TestCase(PackFileContainerType.SystemFolder, "PackFileTree.ConfirmRecycle")]
        [TestCase(PackFileContainerType.Normal, "PackFileTree.ConfirmDelete")]
        public void CancellingTheConfirmationLeavesTheFolderAlone(PackFileContainerType type, string confirmation)
        {
            var container = CreateContainer();
            Mock.Get(container).SetupGet(x => x.ContainerType).Returns(type);
            var node = CreateNodePath(CreateRoot(container), "models", NodeType.Directory);
            var service = CreatePackFileService(container);
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.Cancel);
            var command = new DeleteNodeCommand(service.Object, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);

            command.Execute();

            dialogs.Verify(x => x.ShowYesNoBox(confirmation, "PackFileTree.ContextMenu.Delete"), Times.Once);
            service.Verify(x => x.DeleteFolder(container, It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void AProjectFolderThatCannotBeRecycledShowsAnErrorWithoutRetrying()
        {
            var container = CreateContainer();
            Mock.Get(container).SetupGet(x => x.ContainerType).Returns(PackFileContainerType.SystemFolder);
            var node = CreateNodePath(CreateRoot(container), "models", NodeType.Directory);
            var service = CreatePackFileService(container);
            service.Setup(x => x.DeleteFolder(container, "models")).Throws(new IOException("locked"));
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);
            var command = new DeleteNodeCommand(service.Object, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);

            command.Execute();

            service.Verify(x => x.DeleteFolder(container, "models"), Times.Once);
            dialogs.Verify(x => x.ShowDialogBox("PackFileTree.RecycleFailed", "Dialog.ErrorTitle"), Times.Once);
        }

        [Test]
        public void Execute_DeletesFileAfterConfirmation()
        {
            // Arrange
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var node = TreeNodeHelper.FindNode(viewModel, container, "rootfolder\\file.txt");

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);

            // Act
            var command = new DeleteNodeCommand(_packFileService, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);

            command.Execute();

            // Assert
            var packFile = container.FindFile("rootfolder\\file.txt");
            Assert.That(packFile, Is.Null);
        }

        [Test]
        public void Execute_DeletesDirectoryAfterConfirmation()
        {
            // Arrange
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["myfolder\\file1.txt", "myfolder\\file2.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();
            var dirNode = root.Children.First(x => x.NodeType == NodeType.Directory);

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);

            // Act
            var command = new DeleteNodeCommand(_packFileService, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(dirNode);

            command.Execute();

            // Assert
            Assert.That(container.FindFile("myfolder\\file1.txt"), Is.Null);
            Assert.That(container.FindFile("myfolder\\file2.txt"), Is.Null);
        }
    }
}
