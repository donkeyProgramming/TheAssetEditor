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

        // `*` expands everything below a node; the game packs hold about a million
        [TestCase(TreeNode.MaxNodesToExpandAll, true)]
        [TestCase(TreeNode.MaxNodesToExpandAll + 1, false)]
        public void ExpandAll_IsAllowedUpToTheLimit(int nodesBelow, bool allowed)
        {
            var folder = new TreeNode("folder", NodeType.Directory, null);
            var sub = new TreeNode("sub", NodeType.Directory, folder);
            folder.AddChild(sub);
            for (var i = 1; i < nodesBelow; i++)
                sub.AddChild(new TreeNode($"file{i}.txt", NodeType.File, sub));

            Assert.That(folder.CanExpandAll, Is.EqualTo(allowed));
        }
    }
}
