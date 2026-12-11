using Moq;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    [TestFixture]
    internal class SystemFolderContainerTests_Dispose
    {
        private string _tempDir = null!;
        private Mock<IFileSystemAccess> _fileSystemAccess = null!;
        private Mock<IFileSystemWatcher> _mockWatcher = null!;

        [SetUp]
        public void Setup()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "SysFolderDispose_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            var seedPath = Path.Combine(_tempDir, "file.txt");
            File.WriteAllText(seedPath, "content");

            _fileSystemAccess = new Mock<IFileSystemAccess>();
            _fileSystemAccess.Setup(x => x.DirectoryExists(_tempDir)).Returns(true);
            _fileSystemAccess.Setup(x => x.DirectoryGetFiles(_tempDir, "*.*", SearchOption.AllDirectories))
                .Returns([seedPath]);

            _mockWatcher = new Mock<IFileSystemWatcher>();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
        }

        [Test]
        public void Dispose_StopsRaisingEvents()
        {
            var container = PackFileServiceTestHelper.OpenProject(_tempDir, _fileSystemAccess.Object, _mockWatcher.Object);

            container.Dispose();

            _mockWatcher.VerifySet(w => w.EnableRaisingEvents = false);
        }

        [Test]
        public void Dispose_DisposesWatcher()
        {
            var container = PackFileServiceTestHelper.OpenProject(_tempDir, _fileSystemAccess.Object, _mockWatcher.Object);

            container.Dispose();

            _mockWatcher.Verify(w => w.Dispose(), Times.Once);
        }

        [Test]
        public void Dispose_ClearsFileList()
        {
            var container = PackFileServiceTestHelper.OpenProject(_tempDir, _fileSystemAccess.Object, _mockWatcher.Object);
            Assert.That(container.GetFileCount(), Is.GreaterThan(0));

            container.Dispose();

            Assert.That(container.GetFileCount(), Is.EqualTo(0));
        }

        [Test]
        public void Dispose_CalledTwice_NoException()
        {
            var container = PackFileServiceTestHelper.OpenProject(_tempDir, _fileSystemAccess.Object, _mockWatcher.Object);

            container.Dispose();
            Assert.DoesNotThrow(() => container.Dispose());
        }

        [Test]
        public void Dispose_WithoutWatcher_NoException()
        {
            var container = PackFileServiceTestHelper.OpenProject(_tempDir, _fileSystemAccess.Object);

            Assert.DoesNotThrow(() => container.Dispose());
            Assert.That(container.GetFileCount(), Is.EqualTo(0));
        }
    }
}
