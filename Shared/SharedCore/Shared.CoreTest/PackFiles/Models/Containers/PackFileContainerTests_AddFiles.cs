using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    [TestFixture(typeof(PackFileContainer))]
    [TestFixture(typeof(SystemFolderContainer))]
    internal class PackFileContainerTests_AddFiles : PackFileContainerTests_TestBase
    {
        public PackFileContainerTests_AddFiles(Type containerType) : base(containerType) { }

        [Test]
        public void AddFiles_AddsMultipleFiles()
        {
            var newFiles = new List<NewPackFileEntry>
            {
                new("dir", new PackFile("a.txt", new MemorySource([1]))),
                new("", new PackFile("root.txt", new MemorySource([2])))
            };

            var added = Writable.AddFiles(newFiles);
            Assert.That(added.Count, Is.EqualTo(2));
            Assert.That(_container.ContainsFile("dir\\a.txt"), Is.True);
            Assert.That(_container.ContainsFile("root.txt"), Is.True);
        }

        [Test]
        public void AddFiles_EmptyFileName_Throws()
        {
            Assert.Throws<Exception>(() =>
                Writable.AddFiles([new NewPackFileEntry("dir", new PackFile("", new MemorySource([1])))]));
        }
    }
}
