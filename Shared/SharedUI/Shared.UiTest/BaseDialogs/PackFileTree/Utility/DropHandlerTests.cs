using Shared.Ui.BaseDialogs.PackFileTree.Utility;

namespace Shared.UiTest.BaseDialogs.PackFileTree.Utility
{
    [TestFixture]
    internal class DropHandlerTests : PackFileTreeTestBase
    {
        [Test]
        public void DragFileToNewFolder_MovesFileUnderTargetFolder()
        {
            AddPackFiles(false, "myPack", @"c:\myPack.pack",
                @"foldera\file1.txt",
                @"folderb\file2.txt");

            var browser = PackFileBrowser();
            var root = browser.Files[0];

            var folderA = PackFileBrowserViewModelTestHelper.GetFromPath(root, "foldera");
            var folderB = PackFileBrowserViewModelTestHelper.GetFromPath(root, "folderb");
            var file1 = PackFileBrowserViewModelTestHelper.GetFromPath(root, @"foldera\file1.txt");

            Assert.That(file1, Is.Not.Null);
            Assert.That(folderB, Is.Not.Null);
            Assert.That(DropHandler.AllowDrop(file1!, folderB!, _packFileService), Is.True);

            var result = DropHandler.Drop(file1!, folderB!, _packFileService, (_, _) => false);

            Assert.That(result, Is.True);
            var movedNode = PackFileBrowserViewModelTestHelper.GetFromPath(root, @"folderb\file1.txt");
            Assert.That(movedNode, Is.Not.Null);
            var oldNode = PackFileBrowserViewModelTestHelper.GetFromPath(root, @"foldera\file1.txt");
            Assert.That(oldNode, Is.Null);

            // Verify the file path is updated in the container
            var movedFile = _packFileService.FindFile(@"folderb\file1.txt");
            Assert.That(movedFile, Is.Not.Null);
            var oldFile = _packFileService.FindFile(@"foldera\file1.txt");
            Assert.That(oldFile, Is.Null);
        }

        [Test]
        public void ADroppedFile_GoesBackWithUndo()
        {
            AddPackFiles(false, "myPack", @"c:\myPack.pack", @"foldera\file1.txt", @"folderb\file2.txt");
            var browser = PackFileBrowser();
            var root = browser.Files[0];

            browser.Drop(PackFileBrowserViewModelTestHelper.GetFromPath(root, @"foldera\file1.txt")!, PackFileBrowserViewModelTestHelper.GetFromPath(root, "folderb"));
            Assert.That(PackFileBrowserViewModelTestHelper.GetFromPath(root, @"folderb\file1.txt"), Is.Not.Null);

            _history.Undo();

            Assert.That(PackFileBrowserViewModelTestHelper.GetFromPath(root, @"foldera\file1.txt"), Is.Not.Null);
            Assert.That(PackFileBrowserViewModelTestHelper.GetFromPath(root, @"folderb\file1.txt"), Is.Null);
            Assert.That(_history.CanUndo, Is.False);
        }

        [Test]
        public void ADropThatChangesNothing_IsNoStep()
        {
            AddPackFiles(false, "myPack", @"c:\myPack.pack", @"foldera\file1.txt");
            var browser = PackFileBrowser();
            var root = browser.Files[0];

            browser.Drop(PackFileBrowserViewModelTestHelper.GetFromPath(root, @"foldera\file1.txt")!, PackFileBrowserViewModelTestHelper.GetFromPath(root, "foldera"));

            Assert.That(_history.CanUndo, Is.False);
        }

        [Test]
        public void DragFolderUnderFolder_IsRejected()
        {
            AddPackFiles(false, "myPack", @"c:\myPack.pack",
                @"foldera\file1.txt",
                @"folderb\file2.txt");

            var browser = PackFileBrowser();
            var root = browser.Files[0];

            var folderA = PackFileBrowserViewModelTestHelper.GetFromPath(root, "foldera");
            var folderB = PackFileBrowserViewModelTestHelper.GetFromPath(root, "folderb");

            Assert.That(folderA, Is.Not.Null);
            Assert.That(folderB, Is.Not.Null);
            Assert.That(DropHandler.AllowDrop(folderA!, folderB!, _packFileService), Is.False);

            var result = DropHandler.Drop(folderA!, folderB!, _packFileService, (_, _) => false);

            Assert.That(result, Is.False);

            // Verify the file path is unchanged in the container
            var originalFile = _packFileService.FindFile(@"foldera\file1.txt");
            Assert.That(originalFile, Is.Not.Null);
        }

        [Test]
        public void DragFileInCaPack_IsRejected()
        {
            AddPackFiles(true, "caPack", @"c:\caPack.pack",
                @"foldera\file1.txt",
                @"folderb\file2.txt");

            var browser = PackFileBrowser();
            var root = browser.Files[0];

            var folderB = PackFileBrowserViewModelTestHelper.GetFromPath(root, "folderb");
            var file1 = PackFileBrowserViewModelTestHelper.GetFromPath(root, @"foldera\file1.txt");

            Assert.That(file1, Is.Not.Null);
            Assert.That(folderB, Is.Not.Null);
            Assert.That(DropHandler.AllowDrop(file1!, folderB!, _packFileService), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DroppingOntoAFileOfTheSameName_ReplacesItOnlyWhenToldTo(bool mayReplace)
        {
            var container = AddPackFiles(false, "myPack", @"c:\myPack.pack", @"foldera\file.txt", @"folderb\file.txt");
            var root = PackFileBrowser().Files[0];
            var dragged = container.FindFile(@"foldera\file.txt");
            var existing = container.FindFile(@"folderb\file.txt");

            var result = DropHandler.Drop(
                PackFileBrowserViewModelTestHelper.GetFromPath(root, @"foldera\file.txt")!,
                PackFileBrowserViewModelTestHelper.GetFromPath(root, "folderb")!, _packFileService, (_, _) => mayReplace);

            Assert.That(result, Is.EqualTo(mayReplace));
            Assert.That(container.FindFile(@"folderb\file.txt"), Is.SameAs(mayReplace ? dragged : existing));
            Assert.That(container.FindFile(@"foldera\file.txt"), mayReplace ? Is.Null : Is.SameAs(dragged));
            Assert.That(PackFileBrowserViewModelTestHelper.GetFromPath(root, "folderb")!.Children, Has.Count.EqualTo(1));
        }

        [Test]
        public void DroppingAFileNamedLikeAFolderThere_IsRefused()
        {
            var container = AddPackFiles(false, "myPack", @"c:\myPack.pack", @"foldera\textures", @"folderb\textures\a.dds");
            var root = PackFileBrowser().Files[0];
            var dragged = container.FindFile(@"foldera\textures");

            var result = DropHandler.Drop(
                PackFileBrowserViewModelTestHelper.GetFromPath(root, @"foldera\textures")!,
                PackFileBrowserViewModelTestHelper.GetFromPath(root, "folderb")!, _packFileService, (_, _) => true);

            Assert.That(result, Is.False);
            Assert.That(container.FindFile(@"foldera\textures"), Is.SameAs(dragged));
        }
    }
}
