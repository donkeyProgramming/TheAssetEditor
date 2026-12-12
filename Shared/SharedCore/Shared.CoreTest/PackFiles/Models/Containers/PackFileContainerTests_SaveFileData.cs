using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    [TestFixture(typeof(PackFileContainer))]
    [TestFixture(typeof(SystemFolderContainer))]
    internal class PackFileContainerTests_SaveFileData : PackFileContainerTests_TestBase
    {
        public PackFileContainerTests_SaveFileData(Type containerType) : base(containerType) { }

        [Test]
        public void SaveFileData_UpdatesMemorySource()
        {
            if (IsSystemFolderContainer)
            {
                // SystemFolderContainer.AddOrUpdateFile creates a new PackFile internally,
                // so we must re-fetch the stored reference after adding.
                Writable.AddOrUpdateFile("new.txt", new PackFile("new.txt", new MemorySource([1])));
                var storedFile = _container.FindFile("new.txt")!;
                Writable.SaveFileData(storedFile, [9, 8, 7]);
                Assert.That(storedFile.DataSource.ReadData(), Is.EqualTo(new byte[] { 9, 8, 7 }));
                return;
            }

            var file = new PackFile("new.txt", new MemorySource([1]));
            Writable.AddOrUpdateFile("new.txt", file);
            Writable.SaveFileData(file, [9, 8, 7]);

            Assert.That(file.DataSource.ReadData(), Is.EqualTo(new byte[] { 9, 8, 7 }));
        }
    }
}
