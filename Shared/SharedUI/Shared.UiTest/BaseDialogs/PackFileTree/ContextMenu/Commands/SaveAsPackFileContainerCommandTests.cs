using Shared.Core.Games;
using Test.TestingUtility.TestUtility;
using Moq;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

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

            var command = new SaveAsPackFileContainerCommand(_packFileService, new ApplicationSettingsService(GameTypeEnum.Warhammer3), new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.ShouldAdd(root), Is.True);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var command = new SaveAsPackFileContainerCommand(_packFileService, new ApplicationSettingsService(GameTypeEnum.Warhammer3), new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.IsEnabled(root), Is.True);
        }

        [Test]
        public void Execute_SaveDialogCancelled_DoesNotSave()
        {
            var (root, packFileService, dialogs) = CreateSaveAs(new SystemSaveFileDialogResult(false, null));

            CreateCommand(root, packFileService, dialogs).Execute();

            packFileService.Verify(x => x.SavePackContainer(It.IsAny<IPackFileContainer>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<GameInformation>()), Times.Never);
            Assert.That(((RootTreeNode)root).UnsavedChanges.HasChanges, Is.True);
        }

        [Test]
        public void Execute_SaveDialogConfirmed_SavesAndResetsUnsavedFlag()
        {
            var (root, packFileService, dialogs) = CreateSaveAs(new SystemSaveFileDialogResult(true, SavedPath));

            CreateCommand(root, packFileService, dialogs).Execute();

            var container = TreeNodeHelper.GetPackFileContainer(root);
            packFileService.Verify(x => x.SavePackContainer(container, SavedPath, false, It.IsAny<GameInformation>()), Times.Once);
            Assert.That(((RootTreeNode)root).UnsavedChanges.HasChanges, Is.False);
            dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void Execute_SaveFails_ShowsTheErrorAndKeepsUnsavedFlag()
        {
            var (root, packFileService, dialogs) = CreateSaveAs(new SystemSaveFileDialogResult(true, SavedPath));
            packFileService.Setup(x => x.SavePackContainer(It.IsAny<IPackFileContainer>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<GameInformation>()))
                .Throws(new System.IO.IOException("disk full"));

            CreateCommand(root, packFileService, dialogs).Execute();

            dialogs.Verify(x => x.ShowDialogBox("PackFileTree.SaveFailed", It.IsAny<string>()), Times.Once);
            Assert.That(((RootTreeNode)root).UnsavedChanges.HasChanges, Is.True);
        }

        const string SavedPath = @"c:\output\saved.pack";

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
            var command = new SaveAsPackFileContainerCommand(packFileService.Object, new ApplicationSettingsService(GameTypeEnum.Warhammer3), dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(root);
            return command;
        }
    }
}
