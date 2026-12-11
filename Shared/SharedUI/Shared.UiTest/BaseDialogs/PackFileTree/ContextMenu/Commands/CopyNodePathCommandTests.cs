using Test.TestingUtility.TestUtility;
using Shared.Core.Services;
using System.Threading;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu.Commands;
using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.UiTest.BaseDialogs.PackFileTree.ContextMenu.Commands
{
    [TestFixture]
    internal class CopyNodePathCommandTests : ContextMenuCommandTestBase
    {
        [Test]
        public void ShouldAdd_ReturnsTrueForFile()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["folder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var file = TreeNodeHelper.FindNode(viewModel, container, "folder\\file.txt");

            var command = new CopyNodePathCommand(new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.ShouldAdd(file), Is.True);
        }

        [Test]
        public void IsEnabled_ReturnsTrue()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["folder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var file = TreeNodeHelper.FindNode(viewModel, container, "folder\\file.txt");

            var command = new CopyNodePathCommand(new LocalizationManager(), MockScopedLogger.Create());

            Assert.That(command.IsEnabled(file), Is.True);
        }

        [Test]
        public void Execute_CopiesNodePathToClipboard()
        {
            var container = AddPackFiles(false, "modfile", "c:\\mymod.pack", ["folder\\file.txt"]);
            var viewModel = PackFileBrowser();
            var file = TreeNodeHelper.FindNode(viewModel, container, "folder\\file.txt");

            string? copied = null;
            var command = new CopyNodePathCommand(new LocalizationManager(), MockScopedLogger.Create(), text => copied = text);
            command.Configure(file);

            command.Execute();

            Assert.That(copied, Is.EqualTo("folder\\file.txt"));
        }
    }
}
