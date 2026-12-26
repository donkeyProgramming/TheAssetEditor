using Moq;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.TestUtility;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;
using Test.TestingUtility.TestUtility;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    [TestFixture]
    internal class ClosePackContainerFileCommandTests : ContextMenuCommandTestBase
    {
        [Test]
        public void ShouldAdd_ReturnsTrueForRoot()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();
            var fileNode = TreeNodeHelper.FindNode(viewModel, container, "rootfolder\\file.txt");

            var command = new ClosePackContainerFileCommand(_packFileService, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.ShouldAdd(root), Is.True);
            Assert.That(command.ShouldAdd(fileNode), Is.False);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var command = new ClosePackContainerFileCommand(_packFileService, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.IsEnabled(root), Is.True);
        }

        [Test]
        public void Execute_ConfirmsAndUnloadsPack()
        {
            // Arrange
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);

            // Act
            var command = new ClosePackContainerFileCommand(_packFileService, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(root);

            command.Execute();

            // Assert
            Assert.That(viewModel.Files.Count, Is.EqualTo(0));
        }

        [Test]
        public void Execute_AsksAboutUnsavedChangesOnlyWhenThereAreAny()
        {
            var container = PackFileServiceTestHelper.CreatePackFile("modfile", "c:\\mymod.pack");
            container.AddOrUpdateFile("file.txt", PackFile.CreateFromASCII("file.txt", "content"));
            container.TrackChangesOnDisk();
            _packFileService.AddContainer(container);
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.Cancel);
            var command = new ClosePackContainerFileCommand(_packFileService, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(PackFileBrowser().Files.First());

            command.Execute();
            dialogs.Verify(x => x.ShowYesNoBox("PackFileTree.ConfirmClose", It.IsAny<string>()), Times.Once);

            _packFileService.SetActiveContainer(container);
            _packFileService.SaveFile(container.FindFile("file.txt")!, [1]);
            command.Execute();
            dialogs.Verify(x => x.ShowYesNoBox("EditorManager.UnsavedChanges", It.IsAny<string>()), Times.Once);
            Assert.That(_packFileService.GetAllPackfileContainers(), Does.Contain(container));
        }
    }
}
