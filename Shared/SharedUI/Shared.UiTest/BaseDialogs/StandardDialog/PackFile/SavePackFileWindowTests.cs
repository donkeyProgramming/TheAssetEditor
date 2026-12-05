using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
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
            var owner = PackFileContainer.CreatePackFile("test.pack", "test.pack");
            var root = new RootTreeNode("test.pack", owner);

            var path = SavePackFileWindow.BuildTargetPath(root, null, "new_file.txt", new Mock<IPackFileService>().Object);

            Assert.That(path, Is.EqualTo("new_file.txt"));
        }

        [Test]
        public void BuildTargetPath_RootLevelFileSelection_UsesRootRelativePath()
        {
            var owner = PackFileContainer.CreatePackFile("test.pack", "test.pack");
            var root = new RootTreeNode("test.pack", owner);
            var fileNode = new TreeNode("existing.txt", NodeType.File, root);

            var path = SavePackFileWindow.BuildTargetPath(fileNode, null, "renamed.txt", new Mock<IPackFileService>().Object);

            Assert.That(path, Is.EqualTo("renamed.txt"));
        }

        [Test]
        public void BuildTargetPath_PickedFile_UsesThatFilesPath()
        {
            var owner = PackFileContainer.CreatePackFile("test.pack", "test.pack");
            var root = new RootTreeNode("test.pack", owner);
            var picked = new Shared.Core.PackFiles.Models.PackFile("existing.txt", new MemorySource([1]));
            var packFileService = new Mock<IPackFileService>();
            packFileService.Setup(x => x.GetFullPath(picked)).Returns(@"folder\existing.txt");

            var path = SavePackFileWindow.BuildTargetPath(root, picked, "typed_name.txt", packFileService.Object);

            Assert.That(path, Is.EqualTo(@"folder\existing.txt"));
        }
    }
}
