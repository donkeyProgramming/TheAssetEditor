using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    [TestFixture(typeof(PackFileContainer))]
    [TestFixture(typeof(SystemFolderContainer))]
    internal class PackFileContainerTests_DeleteFile : PackFileContainerTests_TestBase
    {
        public PackFileContainerTests_DeleteFile(Type containerType) : base(containerType) { }

        [Test]
        public void DeleteFile_RemovesFile()
        {
            var file = _container.FindFile("folder\\file.txt")!;

            var deleted = Writable.DeleteFile(file)!;
            Assert.That(deleted.Path, Is.EqualTo("folder\\file.txt"));
            Assert.That(deleted.Files.Values, Is.EqualTo(new[] { file }));
            Assert.That(deleted.IsFolder, Is.False);
            Assert.That(_container.ContainsFile("folder\\file.txt"), Is.False);
        }

        [Test]
        public void DeleteFile_UnknownFile_ReturnsNullForWritableContainer()
        {
            Assert.That(Writable.DeleteFile(new PackFile("x.txt", null)), Is.Null);
        }
    }
}
