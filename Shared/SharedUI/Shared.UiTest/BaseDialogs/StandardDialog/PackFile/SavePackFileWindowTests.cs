using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.TestUtility;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.StandardDialog.PackFile;

namespace Shared.UiTest.BaseDialogs.StandardDialog.PackFile
{
    [TestFixture]
    internal class SavePackFileWindowTests
    {
        [Test]
        public void BuildTargetPath_RootSelection_DoesNotIntroduceLeadingSlash()
        {
            var owner = PackFileServiceTestHelper.CreatePackFile("test.pack", "test.pack");
            var root = new RootTreeNode("test.pack", owner);

            var path = SavePackFileWindow.BuildTargetPath(root, null, "new_file.txt", [".txt"], new Mock<IPackFileService>().Object);

            Assert.That(path, Is.EqualTo("new_file.txt"));
        }

        [Test]
        public void BuildTargetPath_RootLevelFileSelection_UsesRootRelativePath()
        {
            var owner = PackFileServiceTestHelper.CreatePackFile("test.pack", "test.pack");
            var root = new RootTreeNode("test.pack", owner);
            var fileNode = new TreeNode("existing.txt", NodeType.File, root);

            var path = SavePackFileWindow.BuildTargetPath(fileNode, null, "renamed.txt", [".txt"], new Mock<IPackFileService>().Object);

            Assert.That(path, Is.EqualTo("renamed.txt"));
        }

        [Test]
        public void BuildTargetPath_PickedFile_UsesThatFilesPath()
        {
            var owner = PackFileServiceTestHelper.CreatePackFile("test.pack", "test.pack");
            var root = new RootTreeNode("test.pack", owner);
            var picked = new Shared.Core.PackFiles.Models.PackFile("existing.txt", new MemorySource([1]));
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetFullPath(picked)).Returns(@"folder\existing.txt");

            var path = SavePackFileWindow.BuildTargetPath(root, picked, "typed_name.txt", [".txt"], packFileService.Object);

            Assert.That(path, Is.EqualTo(@"folder\existing.txt"));
        }

        [TestCase("walk", "walk.anm.meta")]
        [TestCase("walk.anm.meta", "walk.anm.meta")]
        [TestCase("walk.txt", "walk.anm.meta")]
        public void BuildTargetPath_TypedName_EndsWithTheExtension(string typed, string expected)
        {
            var root = new RootTreeNode("test.pack", PackFileServiceTestHelper.CreatePackFile("test.pack", "test.pack"));

            var path = SavePackFileWindow.BuildTargetPath(root, null, typed, [".anm.meta"], new Mock<IPackFileService>().Object);

            Assert.That(path, Is.EqualTo(expected));
        }

        [Test]
        public void FindFileToReplace_LooksInTheEditablePack()
        {
            var editable = PackFileServiceTestHelper.CreatePackFile("test.pack", "test.pack");
            var existing = new Shared.Core.PackFiles.Models.PackFile("a.txt", new MemorySource([1]));
            var packFileService = new Mock<IPackFileService>();
            Assert.That(SavePackFileWindow.FindFileToReplace("a.txt", packFileService.Object), Is.Null);

            packFileService.Setup(x => x.GetEditablePack()).Returns(editable);
            packFileService.Setup(x => x.FindFile("a.txt", editable)).Returns(existing);

            Assert.That(SavePackFileWindow.FindFileToReplace("a.txt", packFileService.Object), Is.SameAs(existing));
            Assert.That(SavePackFileWindow.FindFileToReplace("b.txt", packFileService.Object), Is.Null);
        }
    }
}
