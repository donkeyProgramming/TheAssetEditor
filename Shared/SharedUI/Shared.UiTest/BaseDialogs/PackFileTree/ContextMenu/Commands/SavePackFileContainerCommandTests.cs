using System.IO;
using Moq;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Test.TestingUtility.TestUtility;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    [TestFixture]
    internal class SavePackFileContainerCommandTests : ContextMenuCommandTestBase
    {
        [Test]
        public void ShouldAdd_ReturnsTrueForRoot()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var command = Create(_packFileService, new Mock<IStandardDialogs>().Object);

            Assert.That(command.ShouldAdd(root), Is.True);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var command = Create(_packFileService, new Mock<IStandardDialogs>().Object);

            Assert.That(command.IsEnabled(root), Is.True);
        }

        [Test]
        public void Execute_SavesPackContainer()
        {
            var packPath = Path.Combine(Path.GetTempPath(), "mymod.pack");
            var (container, root) = Pack(packPath);
            var packFileService = new Mock<IPackFileService>();
            var dialogs = new Mock<IStandardDialogs>();
            var command = Create(packFileService.Object, dialogs.Object);
            command.Configure(root);

            command.Execute();

            packFileService.Verify(x => x.SavePackContainer(container.Object, packPath), Times.Once);
            dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void Execute_SystemFolderContainer_SavesToConfiguredOutputLocation()
        {
            var outputDir = Path.Combine(Path.GetTempPath(), "SavePackFileContainerCommandTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outputDir);
            try
            {
                var outputPath = Path.Combine(outputDir, "generated.pack");
                var settings = new PackFileSettings { OutputPath = outputPath };
                var container = new Mock<IPackFileContainer>();
                container.SetupGet(x => x.Name).Returns("project");
                container.SetupGet(x => x.SystemFilePath).Returns(Path.Combine(outputDir, "project"));
                container.SetupGet(x => x.ContainerType).Returns(PackFileContainerType.SystemFolder);
                container.SetupGet(x => x.PackFileSettings).Returns(settings);
                container.SetupProperty(x => x.IsReadOnly, false);

                var root = new RootTreeNode("project", container.Object);
                var dialogs = new Mock<IStandardDialogs>();
                dialogs.Setup(x => x.ShowWaitCursor()).Returns(new Mock<IWaitCursor>().Object);
                var packFileService = new Mock<IPackFileService>();

                var command = Create(packFileService.Object, dialogs.Object);
                command.Configure(root);

                command.Execute();

                packFileService.Verify(x => x.SavePackContainer(container.Object, outputPath), Times.Once);
            }
            finally
            {
                Directory.Delete(outputDir, true);
            }
        }

        private static (Mock<IPackFileContainer> Container, RootTreeNode Root) Pack(string packPath)
        {
            var container = new Mock<IPackFileContainer>();
            container.SetupGet(x => x.Name).Returns("mymod");
            container.SetupGet(x => x.SystemFilePath).Returns(packPath);
            container.SetupGet(x => x.ContainerType).Returns(PackFileContainerType.Normal);
            container.SetupGet(x => x.PackFileSettings).Returns(new PackFileSettings());
            container.SetupProperty(x => x.IsReadOnly, false);
            return (container, new RootTreeNode("mymod", container.Object));
        }

        private static SavePackFileContainerCommand Create(IPackFileService packFileService, IStandardDialogs dialogs) =>
            new(new PackSaveService(packFileService, dialogs, MockScopedLogger.Create()), dialogs, new LocalizationManager(), MockScopedLogger.Create());
    }
}
