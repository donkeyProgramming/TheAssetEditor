using Shared.Core.PackFiles.Models.Containers;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    [TestFixture(typeof(PackFileContainer))]
    [TestFixture(typeof(SystemFolderContainer))]
    internal class PackFileContainerTests_RenameDirectory : PackFileContainerTests_TestBase
    {
        public PackFileContainerTests_RenameDirectory(Type containerType) : base(containerType) { }

        [Test]
        public void RenameDirectory_RenamesNode()
        {
            var newPath = Writable.RenameDirectory("models", "newmodels");
            Assert.That(newPath, Is.EqualTo("newmodels"));
            Assert.That(_container.ContainsFile("newmodels\\unit.model"), Is.True);
        }
    }
}
