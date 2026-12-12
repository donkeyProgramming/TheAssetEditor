using Shared.TestUtility;
using Shared.Ui.BaseDialogs.PackFileTree;

namespace Shared.UiTest.BaseDialogs.PackFileTree
{
    internal class TreeNodeTests
    {
        [Test]
        public void DirectoryWithoutChildren_StartsEmpty()
        {
            var container = PackFileServiceTestHelper.CreatePackFile("test.pack", "test.pack");

            var directoryNode = new TreeNode("documents", NodeType.Directory, null);

            Assert.That(directoryNode.Children, Is.Empty,
                "Directories should start empty until the view model adds real child nodes.");
        }
    }
}
