using Shared.Core.PackFiles.Models.Containers;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    [TestFixture(typeof(PackFileContainer))]
    [TestFixture(typeof(SystemFolderContainer))]
    internal class PackFileContainerTests_MoveFile : PackFileContainerTests_TestBase
    {
        public PackFileContainerTests_MoveFile(Type containerType) : base(containerType) { }

        [Test]
        public void MoveFile_MovesFile()
        {
            var file = _container.FindFile("folder\\file.txt")!;

            Writable.MoveFile(file, "other");
            Assert.That(_container.ContainsFile("other\\file.txt"), Is.True);
            Assert.That(_container.ContainsFile("folder\\file.txt"), Is.False);
        }

        [Test]
        public void MoveFile_ToRoot_UsesRootRelativePath()
        {
            var file = _container.FindFile("folder\\file.txt")!;

            Writable.MoveFile(file, string.Empty);

            Assert.That(_container.ContainsFile("file.txt"), Is.True);
            Assert.That(_container.ContainsFile("\\file.txt"), Is.False);
            Assert.That(_container.ContainsFile("folder\\file.txt"), Is.False);
        }
    }
}
