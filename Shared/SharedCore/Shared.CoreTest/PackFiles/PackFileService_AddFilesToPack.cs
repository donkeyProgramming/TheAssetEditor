using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles
{
    internal class PackFileService_AddFilesToPack
    {
        [Test]
        public void AddFilesToPack_MultipleFiles()
        {
            // Arrange
            var pfs = PackFileServiceTestHelper.Create(null);
            pfs.AddContainer(PackFileServiceTestHelper.CreateGamePack("CaPackFile"));

            var container = pfs.AddContainer(PackFileServiceTestHelper.CreatePackFile("Custom", "SystemPath"), true)!;

            var newFiles = new List<NewPackFileEntry>
            {
                new("Directory_0", new PackFile("file0.txt", null)),
                new("Directory_0", new PackFile("file1.txt", null)),

                new("Directory_1", new PackFile("file0.txt", null)),
                new("", new PackFile("rootFile.txt", null))
            };

            // Act
            pfs.AddFilesToPack(container, newFiles);

            // Assert
            Assert.That(container.GetFileCount(), Is.EqualTo(4));
        }

        [Test]
        public void AddFilesToPack_AddToRoot()
        {
            // Arrange
            var pfs = PackFileServiceTestHelper.Create(null);
            pfs.AddContainer(PackFileServiceTestHelper.CreateGamePack("CaPackFile"));

            var container = pfs.AddContainer(PackFileServiceTestHelper.CreatePackFile("Custom", "SystemPath"), true)!;

            var newFiles = new List<NewPackFileEntry>
            {
                new("", new PackFile("rootFile.txt", null))
            };

            // Act
            pfs.AddFilesToPack(container, newFiles);

            // Assert
            Assert.That(container.GetFileCount(), Is.EqualTo(1));
        }

        [Test]
        public void AddFilesToPack_AddToFolder()
        {
            // Arrange
            var pfs = PackFileServiceTestHelper.Create(null);
            pfs.AddContainer(PackFileServiceTestHelper.CreateGamePack("CaPackFile"));

            var container = pfs.AddContainer(PackFileServiceTestHelper.CreatePackFile("Custom", "SystemPath"), true)!;

            var newFiles = new List<NewPackFileEntry>
            {
                new("Directory_0", new PackFile("file0.txt", null)),
                new("Directory_0", new PackFile("file1.txt", null)),

                new("Directory_1", new PackFile("file0.txt", null)),
            };

            // Act
            pfs.AddFilesToPack(container, newFiles);

            // Assert
            Assert.That(container.GetFileCount(), Is.EqualTo(3));
        }


        // Not sure if the behevior here is a bug or feature?
        [Test]
        public void AddFilesToPack_FileNameConflict_override()
        {
            // Arrange
            var pfs = PackFileServiceTestHelper.Create(null);
            pfs.AddContainer(PackFileServiceTestHelper.CreateGamePack("CaPackFile"));

            var container = pfs.AddContainer(PackFileServiceTestHelper.CreatePackFile("Custom", "SystemPath"), true)!;

            var newFiles = new List<NewPackFileEntry>
            {
                new("Directory_0", new PackFile("file0.txt", null)),
                new("Directory_0", new PackFile("file1.txt", null)),

                new("Directory_1", new PackFile("file0.txt", null)),
            };

            // Act
            pfs.AddFilesToPack(container, newFiles);
            pfs.AddFilesToPack(container, newFiles);

            // Assert
            Assert.That(container.GetFileCount(), Is.EqualTo(3));
        }

        [Test]
        public void AddFilesToPack_WhiteSpaceInName()
        {
            // Arrange
            var pfs = PackFileServiceTestHelper.Create(null);
            pfs.AddContainer(PackFileServiceTestHelper.CreateGamePack("CaPackFile"));

            var container = pfs.AddContainer(PackFileServiceTestHelper.CreatePackFile("Custom", "SystemPath"), true)!;

            var newFiles = new List<NewPackFileEntry>
            {
                new("Directory_0  ", new PackFile("file0.txt   ", null)),
            };

            // Act
            pfs.AddFilesToPack(container, newFiles);

            // Assert
            Assert.That(container.GetFileCount(), Is.EqualTo(1));
            Assert.That(container.GetAllFiles().First().Key.Any(char.IsWhiteSpace), Is.EqualTo(false));
            Assert.That(container.GetAllFiles().First().Value.Name.Any(char.IsWhiteSpace), Is.EqualTo(false));
        }

        [Test]
        public void AddFilesToPack_NoFileName()
        {
            // Arrange
            var pfs = PackFileServiceTestHelper.Create(null);
            pfs.AddContainer(PackFileServiceTestHelper.CreateGamePack("CaPackFile"));

            var container = pfs.AddContainer(PackFileServiceTestHelper.CreatePackFile("Custom", "SystemPath"), true)!;

            var newFiles = new List<NewPackFileEntry>
            {
                new("Directory_0", new PackFile("", null)),
            };

            // Act
            Assert.Throws<Exception>(() => pfs.AddFilesToPack(container, newFiles));
        }


        [Test]
        public void AddFilesToPack_CAPackFile()
        {
            // Arrange
            var pfs = PackFileServiceTestHelper.Create(null);
            var caPack = pfs.AddContainer(PackFileServiceTestHelper.CreateGamePack("CaPackFile"));

            var newFiles = new List<NewPackFileEntry>
            {
                new("Directory_0", new PackFile("file0", null)),
            };

            // Act
            Assert.Throws<Exception>(() => pfs.AddFilesToPack(caPack, newFiles));
        }


        [Test]
        public void AddFilesToPack_ReadonlyPackFile()
        {
            // Arrange
            var pfs = PackFileServiceTestHelper.Create(null);
            pfs.EnforceGameFilesMustBeLoaded = false;
            var caPack = pfs.AddContainer(PackFileServiceTestHelper.CreateReadOnlyPack("CaPackFile"));

            var newFiles = new List<NewPackFileEntry>
            {
                new("Directory_0", new PackFile("file0", null)),
            };

            // Act
            Assert.Throws<Exception>(() => pfs.AddFilesToPack(caPack, newFiles));
        }
    }
}
