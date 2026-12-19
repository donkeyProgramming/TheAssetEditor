using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Moq;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles.Models.Containers
{
    // A project folder with a file AE can't read in it, like a game's data folder with a 7 GB pack, opens without that
    // file and says so. It used to fail to open at all.
    [TestFixture]
    internal class SystemFolderContainerTests_LargeFiles
    {
        string _tempDir = null!;
        Mock<IMessageDialogs> _dialogs = null!;

        [SetUp]
        public void Setup()
        {
            _dialogs = new();
            _tempDir = Path.Combine(Path.GetTempPath(), "SysFolderLarge_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_tempDir, "db"));
            File.WriteAllText(Path.Combine(_tempDir, "db", "units.tsv"), "units");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
        }

        SystemFolderContainer Open()
        {
            var factory = new SystemFolderContainerFactory(new FileSystemAccess(), () => Mock.Of<IFileSystemWatcher>(), PackFileServiceTestHelper.CreateSettings(), _dialogs.Object, new LocalizationManager());
            return (SystemFolderContainer)factory.Create(AssetEditorProjectFileService.GetDefaultPath(_tempDir));
        }

        [Test]
        public void AFileOverTheLimit_IsLeftOut_AndTheUserIsTold()
        {
            CreateSparseFile("data.pack", FileSystemSource.MaxFileSize + 1);

            using var container = Open();

            Assert.That(container.GetAllFiles().Keys, Is.EquivalentTo(new[] { @"db\units.tsv" }));
            Assert.That(container.FilesTooLargeToLoad, Is.EqualTo(new[] { "data.pack" }));
            _dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void AFileAtTheLimit_IsLoaded_WithoutAMessage()
        {
            CreateSparseFile("data.pack", FileSystemSource.MaxFileSize);

            using var container = Open();

            Assert.That(container.FindFile("data.pack")!.DataSource.Size, Is.EqualTo(FileSystemSource.MaxFileSize));
            _dialogs.VerifyNoOtherCalls();
        }

        [Test]
        public void OpeningAFileOverTheLimitDirectly_NamesTheFile()
        {
            var path = CreateSparseFile("data.pack", 7_269_673_085);

            var exception = Assert.Throws<FileTooLargeException>(() => new FileSystemSource(path));
            Assert.That(exception!.Message, Does.Contain(path));
        }

        // Has the length without using the disk space
        string CreateSparseFile(string name, long length)
        {
            const uint fsctlSetSparse = 0x900C4;
            var path = Path.Combine(_tempDir, name);
            using var stream = File.Create(path);
            if (!DeviceIoControl(stream.SafeFileHandle, fsctlSetSparse, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero))
                throw new Win32Exception();
            stream.SetLength(length);
            return path;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle device, uint controlCode, IntPtr inBuffer, int inBufferSize, IntPtr outBuffer, int outBufferSize, out int bytesReturned, IntPtr overlapped);
    }
}
