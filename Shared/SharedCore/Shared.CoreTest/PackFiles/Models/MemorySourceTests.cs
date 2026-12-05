using Shared.Core.PackFiles.Models.FileSources;

namespace Shared.CoreTest.PackFiles.Models
{
    // PeekData gives at most the file's own bytes. It used to throw for a file shorter than asked for, and the
    // skeleton index peeks at 100 bytes of every .anim
    internal class MemorySourceTests
    {
        [Test]
        public void PeekData_GivesTheFirstBytes() =>
            Assert.That(new MemorySource([1, 2, 3, 4, 5]).PeekData(3), Is.EqualTo(new byte[] { 1, 2, 3 }));

        [Test]
        public void PeekData_GivesTheWholeFileWhenItIsShorter() =>
            Assert.That(new MemorySource([1, 2, 3]).PeekData(100), Is.EqualTo(new byte[] { 1, 2, 3 }));

        [Test]
        public void PeekData_GivesNothingForAnEmptyFile() =>
            Assert.That(new MemorySource([]).PeekData(100), Is.Empty);
    }
}
