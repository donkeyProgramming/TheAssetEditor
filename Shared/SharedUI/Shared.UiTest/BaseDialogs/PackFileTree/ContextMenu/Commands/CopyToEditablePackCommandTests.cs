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
    internal class CopyToEditablePackCommandTests : ContextMenuCommandTestBase
    {
        [Test]
        public void ShouldAdd_ReturnsTrueWhenEditablePackExists()
        {
            var source = AddPackFiles(false, "source", "c:\\source.pack", ["folder\\file.txt"]);
            var target = AddPackFiles(false, "target", "c:\\target.pack", []);
            _packFileService.SetEditablePack(target);

            var viewModel = PackFileBrowser();
            var node = TreeNodeHelper.FindNode(viewModel, source, "folder\\file.txt");

            var command = new CopyToEditablePackCommand(_packFileService, _history, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.ShouldAdd(node), Is.True);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            var source = AddPackFiles(false, "source", "c:\\source.pack", ["folder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var node = TreeNodeHelper.FindNode(viewModel, source, "folder\\file.txt");

            var command = new CopyToEditablePackCommand(_packFileService, _history, new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.IsEnabled(node), Is.True);
        }

        [Test]
        public void Execute_CopiesChildFilesToEditablePack()
        {
            // Arrange
            var source = AddPackFiles(false, "source", "c:\\source.pack", ["folder\\file.txt"]);
            var target = AddPackFiles(false, "target", "c:\\target.pack", []);
            _packFileService.SetEditablePack(target);

            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First(x => (x as RootTreeNode)!.Owner == source);
            var folder = root.Children.First(x => x.NodeType == NodeType.Directory);

            var dialogs = new Mock<IStandardDialogs>();
            var waitCursor = new Mock<IWaitCursor>();
            dialogs.Setup(x => x.ShowWaitCursor()).Returns(waitCursor.Object);

            // Act
            var command = new CopyToEditablePackCommand(_packFileService, _history, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(folder);

            command.Execute();

            // Assert
            var copiedFile = target.FindFile("folder\\file.txt");
            Assert.That(copiedFile, Is.Not.Null);

            _history.Undo();
            Assert.That(target.GetFileCount(), Is.Zero);
            Assert.That(source.GetFileCount(), Is.EqualTo(1));
        }

        [Test]
        public void OnlyAFileThatWouldReplaceTheProjectFile_IsLeftOut()
        {
            using var folder = new TemporaryProjectFolder();
            using var project = folder.Open();
            var projectFileName = Path.GetFileName(folder.SettingsPath).ToLowerInvariant();
            var source = AddPackFiles(false, "source", "c:\\source.pack", [projectFileName, "other.aeproj", "folder\\file.txt"]);
            _packFileService.AddContainer(project);
            _packFileService.SetEditablePack(project);
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowWaitCursor()).Returns(new Mock<IWaitCursor>().Object);

            var command = new CopyToEditablePackCommand(_packFileService, _history, dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(PackFileBrowser().Files.First(x => (x as RootTreeNode)!.Owner == source));
            command.Execute();

            Assert.That(project.GetAllFiles().Keys, Is.EquivalentTo(new[] { "other.aeproj", "folder\\file.txt" }));
            Assert.That(File.ReadAllText(folder.SettingsPath), Does.Contain("OutputPath"));
            dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }
    }
}
