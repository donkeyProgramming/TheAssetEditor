using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Settings;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;

namespace Shared.UiTest.BaseDialogs.PackFileTree
{
    internal class PackFileBrowserVisibilityTests : PackFileTreeTestBase
    {
        private PackFileBrowserViewModel BrowserWithoutGameFiles() =>
            new(new ApplicationSettingsService(), null!, ContextMenuType.None, _packFileService, _eventHub, null!, showCaFiles: false, showFoldersOnly: false);

        [Test]
        public void GamePackAddedLater_StaysHidden()
        {
            var viewModel = BrowserWithoutGameFiles();

            AddPackFiles(true, "game", "c:\\game.pack", "folder\\file.txt");
            var mod = AddPackFiles(false, "mod", "c:\\mod.pack", "folder\\file.txt");

            Assert.That(viewModel.Files.Select(x => x.Owner), Is.EqualTo(new[] { mod }));
        }

        [Test]
        public void FileAddedInOtherCase_ReplacesTheNodeInTheSameFolder()
        {
            var mod = AddPackFiles(false, "mod", "c:\\mod.pack", "Folder\\File.txt");
            var viewModel = PackFileBrowser();

            _packFileService.AddFilesToPack(mod, [new NewPackFileEntry("folder", PackFile.CreateFromASCII("file.TXT", "new"))]);

            var folder = viewModel.Files.Single().Children.Single();
            Assert.That(folder.Children, Has.Count.EqualTo(1));
            Assert.That(folder.Children.Single().UnsavedChanged, Is.True);
        }
    }
}
