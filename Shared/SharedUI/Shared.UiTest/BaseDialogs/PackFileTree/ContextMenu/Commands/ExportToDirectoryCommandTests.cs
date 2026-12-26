using System.Collections.Concurrent;
using Moq;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Test.TestingUtility.TestUtility;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    [TestFixture]
    internal class ExportToDirectoryCommandTests : ContextMenuCommandTestBase
    {
        [Test]
        public void ShouldAdd_ReturnsTrueForRoot()
        {
            AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var command = new ExportToDirectoryCommand(new PackExportService(new Mock<IFileSystemAccess>().Object), new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.ShouldAdd(root), Is.True);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var command = new ExportToDirectoryCommand(new PackExportService(new Mock<IFileSystemAccess>().Object), new Mock<IStandardDialogs>().Object, new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.IsEnabled(root), Is.True);
        }

        [Test]
        public void Execute_DialogCancelled_DoesNotExport()
        {
            // Arrange
            AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var root = viewModel.Files.First();

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowSystemFolderBrowserDialog()).Returns(new SystemBrowseFolderDialogResult(false, null));
            dialogs.Setup(x => x.ShowPackExportFilterDialog(It.IsAny<PackExportAnalysis>())).Returns((PackExportAnalysis a) => IncludeEverything(a));
            var fileSystem = new Mock<IFileSystemAccess>();

            // Act
            var command = new ExportToDirectoryCommand(new PackExportService(fileSystem.Object), dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(root);

            command.Execute();

            // Assert
            fileSystem.Verify(x => x.FileWriteAllBytesCreatingDirectory(It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never);
        }

        [Test]
        public void Execute_FilterDialogCancelled_DoesNotExport()
        {
            AddPackFiles(false, "modfile", "c:\\mymod.pack", ["rootfolder\\file.txt"]);
            var root = PackFileBrowser().Files.First();

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowPackExportFilterDialog(It.IsAny<PackExportAnalysis>())).Returns((PackExportFilter?)null);
            var fileSystem = new Mock<IFileSystemAccess>();

            var command = new ExportToDirectoryCommand(new PackExportService(fileSystem.Object), dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(root);
            command.Execute();

            dialogs.Verify(x => x.ShowSystemFolderBrowserDialog(), Times.Never);
            fileSystem.Verify(x => x.FileWriteAllBytesCreatingDirectory(It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never);
        }

        [Test]
        public void Execute_OnlyExportsCheckedFoldersAndFormats()
        {
            AddPackFiles(false, "modfile", "c:\\mymod.pack", [@"data\a.wav", @"data\b.xml", @"other\c.wav", "root.wav"]);
            var root = PackFileBrowser().Files.First();

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowSystemFolderBrowserDialog()).Returns(new SystemBrowseFolderDialogResult(true, @"C:\export"));
            dialogs.Setup(x => x.ShowPackExportFilterDialog(It.IsAny<PackExportAnalysis>()))
                .Returns((PackExportAnalysis a) => new PackExportFilter(a, ["data", ""], [".wav"]));
            // Export writes several files at once
            var written = new ConcurrentBag<string>();
            var fileSystem = new Mock<IFileSystemAccess>();
            fileSystem.Setup(x => x.FileWriteAllBytesCreatingDirectory(It.IsAny<string>(), It.IsAny<byte[]>())).Callback((string file, byte[] _) => written.Add(file));

            var command = new ExportToDirectoryCommand(new PackExportService(fileSystem.Object), dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(root);
            command.Execute();

            Assert.That(written, Is.EquivalentTo(new[] { @"C:\export\data\a.wav", @"C:\export\root.wav" }));
        }

        private static PackExportFilter IncludeEverything(PackExportAnalysis a) =>
            new(a, a.RootFolders.Select(x => x.Name), a.Extensions.Select(x => x.Name));

        // Where each file ends up when the node at "path" is exported; "" is the pack itself
        [TestCase("", new[] { @"data\data\unit.mesh", @"data\other.txt", @"data2\x.txt", "root.txt" })]
        [TestCase("data", new[] { @"data\data\unit.mesh", @"data\other.txt" })]
        [TestCase(@"data\data", new[] { @"data\unit.mesh" })]
        [TestCase(@"data\data\unit.mesh", new[] { "unit.mesh" })]
        [TestCase("root.txt", new[] { "root.txt" })]
        public void Execute_ExportsTheNodeUnderItsOwnName(string path, string[] expected)
        {
            AddPackFiles(false, "modfile", "c:\\mymod.pack", [@"data\data\unit.mesh", @"data\other.txt", @"data2\x.txt", "root.txt"]);
            TreeNode node = PackFileBrowser().Files.First();
            foreach (var name in path.Split('\\', StringSplitOptions.RemoveEmptyEntries))
                node = node.Children.First(x => x.Name == name);

            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowSystemFolderBrowserDialog()).Returns(new SystemBrowseFolderDialogResult(true, @"C:\export"));
            dialogs.Setup(x => x.ShowPackExportFilterDialog(It.IsAny<PackExportAnalysis>())).Returns((PackExportAnalysis a) => IncludeEverything(a));
            // Export writes several files at once
            var written = new ConcurrentBag<string>();
            var fileSystem = new Mock<IFileSystemAccess>();
            fileSystem.Setup(x => x.FileWriteAllBytesCreatingDirectory(It.IsAny<string>(), It.IsAny<byte[]>())).Callback((string file, byte[] _) => written.Add(file));
            var command = new ExportToDirectoryCommand(new PackExportService(fileSystem.Object), dialogs.Object, new LocalizationManager(), MockScopedLogger.Create());
            command.Configure(node);

            command.Execute();

            Assert.That(written, Is.EquivalentTo(expected.Select(x => @"C:\export\" + x)));
            dialogs.Verify(x => x.ShowDialogBox("PackFileTree.Exported", It.IsAny<string>()), Times.Once);
        }

        [TestCase(@"..\escaped.txt")]
        [TestCase(@"data\..\moved.txt")]
        [TestCase("hidden:stream.txt")]
        public void Export_FileThatWouldBeWrittenElsewhere_IsLeftOut_TheRestIsWritten(string path)
        {
            var pack = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["root.txt", path]);
            var fileSystem = new Mock<IFileSystemAccess>();

            var result = new PackExportService(fileSystem.Object).Export(pack, "", @"C:\export");

            Assert.That(result.ExportedCount, Is.EqualTo(1));
            Assert.That(result.LeftOut, Has.Count.EqualTo(1));
            fileSystem.Verify(x => x.FileWriteAllBytesCreatingDirectory(@"C:\export\root.txt", It.IsAny<byte[]>()), Times.Once);
            fileSystem.Verify(x => x.FileWriteAllBytesCreatingDirectory(It.IsAny<string>(), It.IsAny<byte[]>()), Times.Once);
        }
    }
}
