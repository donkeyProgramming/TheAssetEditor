using Shared.Core.PackFiles.Models.FileSources;

namespace Shared.CoreTest.PackFiles.Models
{
    // Reading a file must not ask for write access: a read-only file, or one in a folder the user can't write to,
    // threw UnauthorizedAccessException, and one another program had open threw IOException
    internal class FileSystemSourceTests
    {
        string _path = null!;

        [SetUp]
        public void Setup()
        {
            _path = Path.Combine(Path.GetTempPath(), "FileSystemSourceTests_" + Guid.NewGuid().ToString("N") + ".bin");
            File.WriteAllBytes(_path, [1, 2, 3, 4, 5]);
        }

        [TearDown]
        public void TearDown()
        {
            File.SetAttributes(_path, FileAttributes.Normal);
            File.Delete(_path);
        }

        [Test]
        public void PeekData_ReadsAReadOnlyFile()
        {
            File.SetAttributes(_path, FileAttributes.ReadOnly);

            Assert.That(new FileSystemSource(_path).PeekData(3), Is.EqualTo(new byte[] { 1, 2, 3 }));
        }

        [Test]
        public void PeekData_ReadsAFileAnotherProgramHasOpenForWriting()
        {
            using var other = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

            Assert.That(new FileSystemSource(_path).PeekData(3), Is.EqualTo(new byte[] { 1, 2, 3 }));
        }
    }
}
