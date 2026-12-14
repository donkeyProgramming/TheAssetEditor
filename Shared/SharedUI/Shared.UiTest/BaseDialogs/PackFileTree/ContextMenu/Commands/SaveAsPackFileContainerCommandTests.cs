using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.TestUtility;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;
using Test.TestingUtility.TestUtility;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    [TestFixture]
    internal class SaveAsPackFileContainerCommandTests : ContextMenuCommandTestBase
    {
        [Test]
        public void ShouldAdd_ReturnsTrueForRoot()
        {
            AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var command = new SaveAsPackFileContainerCommand(CreateService(_packFileService, new Mock<IStandardDialogs>().Object), new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.ShouldAdd(root), Is.True);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var command = new SaveAsPackFileContainerCommand(CreateService(_packFileService, new Mock<IStandardDialogs>().Object), new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.IsEnabled(root), Is.True);
        }

        // The tree's unsaved marks are cleared by the saved event the real service publishes, as for Save
        [Test]
        public void Execute_SaveDialogCancelled_DoesNotSave()
        {
            var (root, packFileService, dialogs) = CreateSaveAs(new SystemSaveFileDialogResult(false, null));

            CreateCommand(root, packFileService, dialogs).Execute();

            packFileService.Verify(x => x.SavePackContainer(It.IsAny<IPackFileContainer>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
        }

        [Test]
        public void Execute_SaveDialogConfirmed_SavesThePackToTheFilePicked()
        {
            var (root, packFileService, dialogs) = CreateSaveAs(new SystemSaveFileDialogResult(true, SavedPath));

            CreateCommand(root, packFileService, dialogs).Execute();

            var container = TreeNodeHelper.GetPackFileContainer(root);
            packFileService.Verify(x => x.SavePackContainer(container, SavedPath, false), Times.Once);
            dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void Execute_SaveFails_ShowsTheError()
        {
            var (root, packFileService, dialogs) = CreateSaveAs(new SystemSaveFileDialogResult(true, SavedPath));
            packFileService.Setup(x => x.SavePackContainer(It.IsAny<IPackFileContainer>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Throws(new System.IO.IOException("disk full"));

            CreateCommand(root, packFileService, dialogs).Execute();

            dialogs.Verify(x => x.ShowDialogBox(It.Is<string>(m => m.Contains("disk full")), It.IsAny<string>()), Times.Once);
        }

        static readonly string SavedPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "saved.pack");

        // A root with unsaved changes, a mocked service that records the save, and dialogs answering the save dialog
        static (TreeNode Root, Mock<IPackFileService> PackFileService, Mock<IStandardDialogs> Dialogs) CreateSaveAs(SystemSaveFileDialogResult saveDialogResult)
        {
            var container = CreateContainer(name: "modfile", systemFilePath: @"c:\mymod.pack");
            var root = CreateRoot(container);
            ((RootTreeNode)root).UnsavedChanges.MarkChanged(root);

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowSystemSaveFileDialog(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>())).Returns(saveDialogResult);
            dialogs.Setup(x => x.ShowWaitCursor()).Returns(new Mock<IWaitCursor>().Object);

            return (root, CreatePackFileService(container), dialogs);
        }

        static SaveAsPackFileContainerCommand CreateCommand(TreeNode root, Mock<IPackFileService> packFileService, Mock<IStandardDialogs> dialogs)
        {
            var command = new SaveAsPackFileContainerCommand(CreateService(packFileService.Object, dialogs.Object), dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(root);
            return command;
        }

        static PackSaveService CreateService(IPackFileService packFileService, IStandardDialogs dialogs) =>
            new(packFileService, dialogs, PackFileServiceTestHelper.CreateSettings(), new LocalizationManager(), MockScopedLogger.Create());
    }
}
