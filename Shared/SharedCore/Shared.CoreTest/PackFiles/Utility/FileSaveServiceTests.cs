using Shared.Core.Games;
using Shared.TestUtility;
using Moq;
using Serilog;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Test.TestingUtility.TestUtility;

namespace Shared.CoreTest.PackFiles.Utility
{
    internal class FileSaveServiceTests
    {
        IPackFileService _pfs;
        IPackFileContainer _container;
        Mock<IPackFileDialogs> _uiProvider = null!;
        Mock<IGlobalEventHub> _eventHub = null!;
        IScopedLogger _scopedLogger;
        PackFile _fileHandle;

        [SetUp]
        public void Setup()
        {
            _scopedLogger = MockScopedLogger.Create();
            // New mocks for every test, so one test's DisplaySaveDialog setup doesn't answer for the next
            _uiProvider = new();
            _eventHub = new();

            _pfs = TestPackFileService.Create(_eventHub.Object);
            var container = PackFileContainer.CreateCaPackFile("MyTest", "SystemPath");
  
            _pfs.AddContainer(container);
            _container = _pfs.CreateNewPackFileContainer("Output", PackFileVersion.PFH5, PackFileCAType.MOD, true);

            List<NewPackFileEntry> files = [
                new NewPackFileEntry("folder\\subfolder", PackFile.CreateFromBytes("File0.test", [0])),
                new NewPackFileEntry("folder\\subfolder", PackFile.CreateFromBytes("File1.test", [1]))];
            _pfs.AddFilesToPack(_container, files);

            _fileHandle = _pfs.FindFile("folder\\subfolder\\File1.test");
            _eventHub.Invocations.Clear();
            _uiProvider.Invocations.Clear();
        }

        [Test]
        public void Save_NoExistingFile_DontPromptOnConflict()
        {
            // Arrange
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);

            // Act
            var result = saveService.Save("folder\\subfolder2\\File1.test", [3], false);

            // Assert
            Assert.That(_container.GetFileCount(), Is.EqualTo(3));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.DataSource.ReadData(), Is.EqualTo(new byte[] { 3 }));

            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerFilesAddedEvent>()), Times.Once);
            _uiProvider.Verify(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>()), Times.Never);
        }

        [Test]
        public void Save_ExistingFile_DontPromptOnConflict()
        {
            // Arrange
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);

            // Act
            var result = saveService.Save("folder\\subfolder\\File1.test", [3], false);

            // Assert
            Assert.That(_container.GetFileCount(), Is.EqualTo(2));
            Assert.That(result, Is.Not.Null);
            Assert.That(result, Is.EqualTo(_fileHandle));
            Assert.That(result!.DataSource.ReadData(), Is.EqualTo(new byte[] { 3 }));

            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerFilesUpdatedEvent>()), Times.Once);
            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileSavedEvent>()), Times.Once);
            _uiProvider.Verify(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>()), Times.Never);
        }

        [Test]
        public void SaveOpenFile_SavesToItsOwnPath()
        {
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);

            var result = saveService.SaveOpenFile(_fileHandle, ".test", [3]);

            Assert.That(result, Is.SameAs(_fileHandle));
            Assert.That(_fileHandle.DataSource.ReadData(), Is.EqualTo(new byte[] { 3 }));
            _uiProvider.Verify(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>()), Times.Never);
        }

        // An editor with unsaved changes stays open when its file is deleted
        [Test]
        public void SaveOpenFile_DeletedFile_AsksWhereAndLeavesTheOtherOneWithItsNameAlone()
        {
            _pfs.AddFilesToPack(_container, [new NewPackFileEntry("other", PackFile.CreateFromBytes("File1.test", [7]))]);
            _pfs.DeleteFile(_container, _fileHandle);
            _uiProvider.Setup(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, "picked\\new.test"));
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);

            var result = saveService.SaveOpenFile(_fileHandle, ".test", [3]);

            Assert.That(_pfs.GetFullPath(result!), Is.EqualTo("picked\\new.test"));
            Assert.That(_pfs.FindFile("other\\File1.test")!.DataSource.ReadData(), Is.EqualTo(new byte[] { 7 }));
        }

        [Test]
        public void Save_NoExistingFile_PromptOnConflict()
        {
            // Arrange
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);

            // Act
            var result = saveService.Save("folder\\subfolder2\\File1.test", [3], true);

            // Assert
            Assert.That(_container.GetFileCount(), Is.EqualTo(3));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.DataSource.ReadData(), Is.EqualTo(new byte[] { 3 }));

            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerFilesAddedEvent>()), Times.Once);
            _uiProvider.Verify(x=>x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>()), Times.Never);
        }

        [Test]
        public void Save_ExistingFile_PromptOnConflict_NewPath()
        {
            // Arrange
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);
            _uiProvider.Setup(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, "folder\\subfolder3\\File1.test"));

            // Act
            var result = saveService.Save("folder\\subfolder\\File1.test", [3], true);

            // Assert
            Assert.That(_container.GetFileCount(), Is.EqualTo(3));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.DataSource.ReadData(), Is.EqualTo(new byte[] { 3 }));
            var lookup = _pfs.FindFile("folder\\subfolder3\\File1.test");
            Assert.That(lookup, Is.Not.Null);

            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerFilesAddedEvent>()), Times.Once);
            _uiProvider.Verify(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>()), Times.Once);
        }


        [Test]
        public void Save_ExistingFile_PromptOnConflict_ExistingPath()
        {
            // Arrange
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);
            _uiProvider.Setup(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, "folder\\subfolder\\File0.test"));

            // Act
            var result = saveService.Save("folder\\subfolder\\File1.test", [3], true);

            // Assert
            Assert.That(_container.GetFileCount(), Is.EqualTo(2));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.DataSource.ReadData(), Is.EqualTo(new byte[] { 3 }));

            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileSavedEvent>()), Times.Once);
            _uiProvider.Verify(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>()), Times.Once);
        }

        [Test]
        public void Save_ExistingFile_PromptOnConflict_Exit()
        {
            // Arrange
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);
            _uiProvider.Setup(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>())).Returns(new SaveDialogResult(false, null, null));

            // Act
            var result = saveService.Save("folder\\subfolder\\File1.test", [3], true);

            // Assert
            Assert.That(_container.GetFileCount(), Is.EqualTo(2));
            Assert.That(result, Is.Null);

            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileSavedEvent>()), Times.Never);
            _uiProvider.Verify(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>()), Times.Once);
        }

        // SaveAs

        [Test]
        public void SaveAs_NameWithoutExtension_ReplacesTheFileItEndsUpAs()
        {
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);
            _uiProvider.Setup(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, "folder\\subfolder\\File1"));
            var existing = _pfs.FindFile("folder\\subfolder\\File1.test", _container);

            var result = saveService.SaveAs(".test", [9]);

            Assert.That(result, Is.SameAs(existing));
            Assert.That(_container.GetFileCount(), Is.EqualTo(2));
            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileSavedEvent>()), Times.Once);
        }

        [Test]
        public void SaveAs_ExtensionWithTwoParts_IsNotDoubled()
        {
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);
            _uiProvider.Setup(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, "folder\\walk.anm.meta"));

            Assert.That(saveService.SaveAs(".anm.meta", [9])!.Name, Is.EqualTo("walk.anm.meta"));
        }

        [Test]
        public void Save_RootPathWithLeadingSlash_CreatesRootLevelFile()
        {
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);

            var result = saveService.Save("\\RootFile.test", [9], false);

            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Name, Is.EqualTo("RootFile.test"));
            Assert.That(_pfs.FindFile("RootFile.test", _container), Is.Not.Null);
            Assert.That(_pfs.FindFile("\\RootFile.test", _container), Is.Null);
            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerFilesAddedEvent>()), Times.Once);
        }

        [Test]
        public void SaveAs_RootPathWithLeadingSlash_CreatesRootLevelFile()
        {
            var saveService = new FileSaveService(_pfs, _uiProvider.Object, _scopedLogger);
            _uiProvider
                .Setup(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>()))
                .Returns(new SaveDialogResult(true, null, "\\RootFile.test"));

            var result = saveService.SaveAs(".test", [9]);

            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Name, Is.EqualTo("RootFile.test"));
            Assert.That(_pfs.FindFile("RootFile.test", _container), Is.Not.Null);
            Assert.That(_pfs.FindFile("\\RootFile.test", _container), Is.Null);
            _eventHub.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerFilesAddedEvent>()), Times.Once);
            _uiProvider.Verify(x => x.DisplaySaveDialog(_pfs, It.IsAny<List<string>>()), Times.Once);
        }
    }
}
