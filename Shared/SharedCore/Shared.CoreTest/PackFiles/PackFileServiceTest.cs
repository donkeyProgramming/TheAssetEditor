using Moq;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.CoreTest.PackFiles.Models.Containers;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles
{
    internal class PackFileServiceTest
    {
        private static PackFileService CreateService(Mock<IGlobalEventHub>? eventHub = null)
        {
            eventHub ??= new Mock<IGlobalEventHub>();
            var pfs = PackFileServiceTestHelper.Create(eventHub.Object);
            return pfs;
        }

        private static PackFileService CreateServiceWithCaPack(Mock<IGlobalEventHub>? eventHub = null)
        {
            var pfs = CreateService(eventHub);
            var ca = PackFileServiceTestHelper.CreateGamePack("CaPack", "ca_path");
            pfs.AddContainer(ca);
            return pfs;
        }

        [Test]
        public void AddContainer_CaPackFile()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = PackFileServiceTestHelper.Create(eventHub.Object);
            var container = PackFileServiceTestHelper.CreateGamePack("MyTest", "SystemPath");
            pfs.AddContainer(container);

            var containers = pfs.GetAllPackfileContainers();
            Assert.That(containers.First(), Is.EqualTo(container));
            Assert.That(pfs.GetActiveContainer(), Is.Null);
            eventHub.Verify(m => m.PublishGlobalEvent(new PackFileContainerAddedEvent(container)), Times.Once);
        }

        [Test]
        public void AddContainer_ReadOnlyPackWithSetActive_AddedButNotMadeActive()
        {
            // Recent Packs reopens every entry with setActive, including read-only reference packs
            var pfs = CreateServiceWithCaPack();
            var editable = PackFileServiceTestHelper.CreatePackFile("Editable", "editable.pack");
            pfs.AddContainer(editable, true);
            var reference = PackFileServiceTestHelper.CreateReadOnlyPack("Reference", "reference.pack");

            pfs.AddContainer(reference, true);

            Assert.That(pfs.GetAllPackfileContainers(), Does.Contain(reference));
            Assert.That(pfs.GetActiveContainer(), Is.EqualTo(editable));
        }

        [Test]
        public void AddContainer_NoGamePacksLoaded_PackOpensAsActive()
        {
            // Load game file on startup can be off, and the game chosen in Settings is all a pack needs
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = PackFileServiceTestHelper.Create(eventHub.Object);
            var container = PackFileServiceTestHelper.CreatePackFile("MyTest", "SystemPath");

            var result = pfs.AddContainer(container, true);

            Assert.That(result, Is.EqualTo(container));
            Assert.That(pfs.GetAllPackfileContainers(), Is.EqualTo(new[] { container }));
            Assert.That(pfs.GetActiveContainer(), Is.EqualTo(container));
            eventHub.Verify(m => m.PublishGlobalEvent(new PackFileContainerAddedEvent(container)), Times.Once);
        }

        [Test]
        public void AddContainer_NoGamePacksLoaded_ReadOnlyPackOpens()
        {
            var pfs = CreateService();
            var reference = PackFileServiceTestHelper.CreateReadOnlyPack("Reference", "reference.pack");

            var result = pfs.AddContainer(reference);

            Assert.That(result, Is.EqualTo(reference));
            Assert.That(pfs.GetActiveContainer(), Is.Null);
        }

        [Test]
        public void AddContainer_NoGamePacksLoaded_ProjectOpensAsActive()
        {
            var folder = Path.Combine(Path.GetTempPath(), "AssetEditorTests", Guid.NewGuid().ToString());
            Directory.CreateDirectory(folder);
            try
            {
                var pfs = CreateService();
                var project = PackFileServiceTestHelper.OpenProject(folder, new FileSystemAccess());

                var result = pfs.AddContainer(project, true);

                Assert.That(result, Is.EqualTo(project));
                Assert.That(pfs.GetActiveContainer(), Is.EqualTo(project));
                project.Dispose();
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void AddContainer_CaPackFileSet()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = PackFileServiceTestHelper.Create(eventHub.Object);
            var caContainer = PackFileServiceTestHelper.CreateGamePack("MyTest", "SystemPath");
            var customContainer = PackFileServiceTestHelper.CreatePackFile("MyTest", "SystemPath2");

            pfs.AddContainer(caContainer);
            pfs.AddContainer(customContainer, true);

            var containers = pfs.GetAllPackfileContainers();
            Assert.That(containers.Count, Is.EqualTo(2));
            Assert.That(pfs.GetActiveContainer(), Is.EqualTo(customContainer));
            eventHub.Verify(m => m.PublishGlobalEvent(new PackFileContainerAddedEvent(caContainer)), Times.Once);
            eventHub.Verify(m => m.PublishGlobalEvent(new PackFileContainerAddedEvent(customContainer)), Times.Once);
            eventHub.Verify(m => m.PublishGlobalEvent(new ActiveContainerChangedEvent(customContainer)), Times.Once);
        }

        // The game's own packs, which are never written back
        [Test]
        public void CachedGamePacks_CantBeChanged()
        {
            var pfs = PackFileServiceTestHelper.Create();
            using var cached = CachedPackFileContainer.CreateFromFileList("Game", PackFileContainerTests_TestBase.TestFiles, useInMemoryDb: true, game: PackFileServiceTestHelper.PackGame.Game, systemFilePath: @"c:\game\data", sourcePackFilePath: @"c:\game\data\pack1.pack");
            cached.IsCaPackFile = true;
            pfs.AddContainer(cached);
            var file = cached.FindFile(@"folder\file.txt")!;

            Assert.Throws<Exception>(() => pfs.AddFilesToPack(cached, [new NewPackFileEntry("new", new PackFile("a.txt", new MemorySource([1])))]));
            Assert.Throws<Exception>(() => pfs.DeleteFile(cached, file));
            Assert.Throws<Exception>(() => pfs.RenameFile(cached, file, "b.txt"));
            Assert.Throws<Exception>(() => pfs.SetActiveContainer(cached));
            Assert.That(cached.ContainsFile(@"folder\file.txt"), Is.True);
        }

        [Test]
        public void AddContainers_Duplicate()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var dialogProvider = new Mock<IMessageDialogs>();
            var pfs = PackFileServiceTestHelper.Create(eventHub.Object, messageDialogs: dialogProvider.Object);
            var caContainer = PackFileServiceTestHelper.CreateGamePack("MyTest", "Systempath");
            var customContainer = PackFileServiceTestHelper.CreatePackFile("MyTest", "SystemPath2");

            pfs.AddContainer(caContainer);
            pfs.AddContainer(customContainer, true);
            pfs.AddContainer(customContainer);

            var containers = pfs.GetAllPackfileContainers();
            Assert.That(containers.Count, Is.EqualTo(2));
            Assert.That(pfs.GetActiveContainer(), Is.EqualTo(customContainer));
            dialogProvider.Verify(m => m.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void IsPackFileLoaded_ReturnsTrue_ForContainerSystemPath()
        {
            var pfs = CreateService();
            var packPath = Path.GetFullPath("direct.pack");
            pfs.AddContainer(PackFileServiceTestHelper.CreateGamePack("Direct", packPath));

            var result = pfs.IsPackFileLoaded(packPath.ToUpperInvariant());

            Assert.That(result, Is.True);
        }

        [Test]
        public void IsPackFileLoaded_ReturnsTrue_ForSourcePackInCachedAggregate()
        {
            var pfs = CreateService();
            var sourcePackPath = Path.GetFullPath("variants.pack");
            using var cached = CachedPackFileContainer.CreateFromFileList(
                "All Game Packs",
                [],
                useInMemoryDb: true,
                systemFilePath: Path.GetDirectoryName(sourcePackPath),
                sourcePackFilePath: sourcePackPath, game: PackFileServiceTestHelper.PackGame.Game);
            cached.IsCaPackFile = true;
            pfs.AddContainer(cached);

            var result = pfs.IsPackFileLoaded(sourcePackPath);

            Assert.That(result, Is.True);
        }

        [Test]
        public void CreateNewPackFileContainer()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = PackFileServiceTestHelper.Create(eventHub.Object);
            var container = PackFileServiceTestHelper.CreateGamePack("MyTest", "SystemPath");
            pfs.AddContainer(container);

            var emptyPackFileContainer = pfs.CreateNewPackFileContainer("Custom", PackFileType.MOD, true);

            var containers = pfs.GetAllPackfileContainers();
            Assert.That(containers.Count(), Is.EqualTo(2));
            Assert.That(pfs.GetActiveContainer(), Is.EqualTo(emptyPackFileContainer));
            eventHub.Verify(m => m.PublishGlobalEvent(new PackFileContainerAddedEvent(container)), Times.Once);
            eventHub.Verify(m => m.PublishGlobalEvent(new PackFileContainerAddedEvent(emptyPackFileContainer)), Times.Once);
        }

        [Test]
        public void CreateNewPackFileContainer_EmptyName_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            Assert.Throws<Exception>(() => pfs.CreateNewPackFileContainer("", PackFileType.MOD));
            Assert.Throws<Exception>(() => pfs.CreateNewPackFileContainer("  ", PackFileType.MOD));
        }

        [Test]
        public void SaveFile_NoActivePackOrProject_ThrowsDescriptiveException()
        {
            var pfs = PackFileServiceTestHelper.Create(null);
            pfs.AddContainer(PackFileServiceTestHelper.CreateGamePack("Ca", "SystemPath"));
            var file = new PackFile("file.txt", new MemorySource([1, 2, 3]));

            var ex = Assert.Throws<Exception>(() => pfs.SaveFile(file, [4, 5, 6]));
            Assert.That(ex.Message, Does.Contain("No active pack or project is set"));
        }

        [Test]
        public void AddContainer_TwoContainersWithNullSystemFilePath_BothAdded()
        {
            var dialogProvider = new Mock<IMessageDialogs>();
            var pfs = PackFileServiceTestHelper.Create(null, messageDialogs: dialogProvider.Object);
            var ca = PackFileServiceTestHelper.CreateGamePack("Ca", "SystemPath");
            pfs.AddContainer(ca);

            var container1 = PackFileServiceTestHelper.CreatePackFile("Pack1");
            var container2 = PackFileServiceTestHelper.CreatePackFile("Pack2");

            pfs.AddContainer(container1);
            var result = pfs.AddContainer(container2);

            Assert.That(result, Is.Not.Null);
            Assert.That(pfs.GetAllPackfileContainers().Count, Is.EqualTo(3));
        }

        [Test]
        public void SetActiveContainer_CaPack_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var caPack = pfs.GetAllPackfileContainers().First();

            Assert.Throws<Exception>(() => pfs.SetActiveContainer(caPack));
        }

        [Test]
        public void SetActiveContainer_Null_ClearsSelection()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = CreateServiceWithCaPack(eventHub);
            var custom = PackFileServiceTestHelper.CreatePackFile("Custom", "SystemPath");
            pfs.AddContainer(custom, true);

            Assert.That(pfs.GetActiveContainer(), Is.EqualTo(custom));
            pfs.SetActiveContainer(null);
            Assert.That(pfs.GetActiveContainer(), Is.Null);
        }

        [Test]
        public void UnloadPackContainer_RemovesContainer()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = CreateServiceWithCaPack(eventHub);
            var custom = PackFileServiceTestHelper.CreatePackFile("Custom", "SystemPath");
            pfs.AddContainer(custom, true);

            pfs.UnloadPackContainer(custom);

            Assert.That(pfs.GetAllPackfileContainers().Count, Is.EqualTo(1));
            Assert.That(pfs.GetActiveContainer(), Is.Null);
            eventHub.Verify(m => m.PublishGlobalEvent(It.IsAny<PackFileContainerRemovedEvent>()), Times.Once);
        }

        [Test]
        public void UnloadPackContainer_InactivePack_DoesNotClearActive()
        {
            var pfs = CreateServiceWithCaPack();
            var pack1 = PackFileServiceTestHelper.CreatePackFile("Pack1", "path1");
            var pack2 = PackFileServiceTestHelper.CreatePackFile("Pack2", "path2");
            pfs.AddContainer(pack1, true);
            pfs.AddContainer(pack2);

            pfs.UnloadPackContainer(pack2);

            Assert.That(pfs.GetActiveContainer(), Is.EqualTo(pack1));
            Assert.That(pfs.GetAllPackfileContainers().Count, Is.EqualTo(2));
        }

        [Test]
        public void GetUnsavedPacks_ReturnsWritablePacksWithUnsavedChanges()
        {
            var pfs = CreateServiceWithCaPack();
            var changed = PackFileServiceTestHelper.CreatePackFile("Changed", "changed.pack");
            var unchanged = PackFileServiceTestHelper.CreatePackFile("Unchanged", "unchanged.pack");
            var reference = PackFileServiceTestHelper.CreatePackFile("Reference", "reference.pack");
            pfs.AddContainer(changed, true);
            pfs.AddContainer(unchanged);
            pfs.AddContainer(reference);
            foreach (var pack in new[] { changed, reference })
                pfs.AddFilesToPack(pack, [new("folder", new PackFile("test.txt", new MemorySource([1, 2, 3])))]);
            reference.IsReadOnly = true;

            Assert.That(pfs.GetUnsavedPacks(), Is.EqualTo(new[] { changed }));
        }

        [Test]
        public void AddFilesToPack_AddsFiles()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = CreateServiceWithCaPack(eventHub);
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "SystemPath");
            pfs.AddContainer(container, true);

            var newFiles = new List<NewPackFileEntry>
            {
                new("folder", new PackFile("test.txt", new MemorySource([1, 2, 3])))
            };

            pfs.AddFilesToPack(container, newFiles);

            Assert.That(container.FindFile("folder\\test.txt"), Is.Not.Null);
            eventHub.Verify(m => m.PublishGlobalEvent(It.IsAny<PackFileContainerFilesAddedEvent>()), Times.Once);
        }

        [Test]
        public void AddFilesToPack_CaPack_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var caPack = pfs.GetAllPackfileContainers().First();
            var newFiles = new List<NewPackFileEntry>
            {
                new("folder", new PackFile("test.txt", new MemorySource([1])))
            };

            Assert.Throws<Exception>(() => pfs.AddFilesToPack(caPack, newFiles));
        }

        [Test]
        public void CopyFileFromOtherPackFile_CopiesData()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = CreateServiceWithCaPack(eventHub);

            var source = PackFileServiceTestHelper.CreatePackFile("Source", "source_path");
            source.AddOrUpdateFile("data\\file.bin", new PackFile("file.bin", new MemorySource([10, 20, 30])));
            pfs.AddContainer(source);

            var target = PackFileServiceTestHelper.CreatePackFile("Target", "target_path");
            pfs.AddContainer(target, true);

            pfs.CopyFileFromOtherPackFile(source, "data\\file.bin", target);

            var copied = target.FindFile("data\\file.bin");
            Assert.That(copied, Is.Not.Null);
            Assert.That(copied.Name, Is.EqualTo("file.bin"));
            Assert.That(copied.DataSource.ReadData(), Is.EqualTo(new byte[] { 10, 20, 30 }));
        }

        [Test]
        public void CopyFileFromOtherPackFile_MissingFile_DoesNothing()
        {
            var pfs = CreateServiceWithCaPack();
            var source = PackFileServiceTestHelper.CreatePackFile("Source", "source_path");
            pfs.AddContainer(source);
            var target = PackFileServiceTestHelper.CreatePackFile("Target", "target_path");
            pfs.AddContainer(target, true);

            pfs.CopyFileFromOtherPackFile(source, "nonexistent\\file.bin", target);

            Assert.That(target.GetFileCount(), Is.EqualTo(0));
        }

        [Test]
        public void CopyFileFromOtherPackFile_TargetIsCaPack_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var caPack = pfs.GetAllPackfileContainers().First();
            var source = PackFileServiceTestHelper.CreatePackFile("Source", "source_path");
            source.AddOrUpdateFile("file.txt", new PackFile("file.txt", new MemorySource([1])));
            pfs.AddContainer(source);

            Assert.Throws<Exception>(() => pfs.CopyFileFromOtherPackFile(source, "file.txt", caPack));
        }

        [Test]
        public void DeleteFile_RemovesFile()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = CreateServiceWithCaPack(eventHub);
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("folder\\test.txt", new PackFile("test.txt", new MemorySource([1])));
            pfs.AddContainer(container, true);

            var file = container.FindFile("folder\\test.txt")!;
            pfs.DeleteFile(container, file);

            Assert.That(container.FindFile("folder\\test.txt"), Is.Null);
            eventHub.Verify(m => m.PublishGlobalEvent(It.IsAny<PackFileContainerFilesRemovedEvent>()), Times.Once);
        }

        [Test]
        public void DeleteFile_CaPack_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var caPack = pfs.GetAllPackfileContainers().First();
            var file = new PackFile("test.txt", new MemorySource([1]));

            Assert.Throws<Exception>(() => pfs.DeleteFile(caPack, file));
        }

        [Test]
        public void DeleteFolder_RemovesFiles()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = CreateServiceWithCaPack(eventHub);
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("folder\\a.txt", new PackFile("a.txt", new MemorySource([1])));
            container.AddOrUpdateFile("folder\\b.txt", new PackFile("b.txt", new MemorySource([2])));
            container.AddOrUpdateFile("other\\c.txt", new PackFile("c.txt", new MemorySource([3])));
            pfs.AddContainer(container, true);

            pfs.DeleteFolder(container, "folder");

            Assert.That(container.FindFile("folder\\a.txt"), Is.Null);
            Assert.That(container.FindFile("folder\\b.txt"), Is.Null);
            Assert.That(container.FindFile("other\\c.txt"), Is.Not.Null);
        }

        [Test]
        public void DeleteFolder_CaPack_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var caPack = pfs.GetAllPackfileContainers().First();

            Assert.Throws<Exception>(() => pfs.DeleteFolder(caPack, "folder"));
        }

        [Test]
        public void MoveFile_ChangesPath()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = CreateServiceWithCaPack(eventHub);
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("old\\test.txt", new PackFile("test.txt", new MemorySource([1, 2])));
            pfs.AddContainer(container, true);

            var file = container.FindFile("old\\test.txt")!;
            pfs.MoveFile(container, file, "new");

            Assert.That(container.FindFile("old\\test.txt"), Is.Null);
            Assert.That(container.FindFile("new\\test.txt"), Is.Not.Null);
        }

        [Test]
        public void MoveFile_CaPack_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var caPack = pfs.GetAllPackfileContainers().First();
            var file = new PackFile("test.txt", new MemorySource([1]));

            Assert.Throws<Exception>(() => pfs.MoveFile(caPack, file, "new"));
        }

        [Test]
        public void RenameFile_ChangesName()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = CreateServiceWithCaPack(eventHub);
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("folder\\old.txt", new PackFile("old.txt", new MemorySource([1])));
            pfs.AddContainer(container, true);

            var file = container.FindFile("folder\\old.txt")!;
            pfs.RenameFile(container, file, "new.txt");

            Assert.That(file.Name, Is.EqualTo("new.txt"));
            eventHub.Verify(m => m.PublishGlobalEvent(It.IsAny<PackFileContainerFilesUpdatedEvent>()), Times.Once);
            eventHub.Verify(m => m.PublishGlobalEvent(new PackFileContainerFileRenamedEvent(container, file, "folder\\old.txt", "folder\\new.txt")), Times.Once);
        }

        [Test]
        public void RenameFile_EmptyName_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("folder\\file.txt", new PackFile("file.txt", new MemorySource([1])));
            pfs.AddContainer(container, true);

            var file = container.FindFile("folder\\file.txt")!;
            Assert.Throws<Exception>(() => pfs.RenameFile(container, file, ""));
            Assert.Throws<Exception>(() => pfs.RenameFile(container, file, "  "));
        }

        [Test]
        public void RenameFile_CaPack_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var caPack = pfs.GetAllPackfileContainers().First();
            var file = new PackFile("test.txt", new MemorySource([1]));

            Assert.Throws<Exception>(() => pfs.RenameFile(caPack, file, "new.txt"));
        }

        [Test]
        public void RenameDirectory_ChangesPath()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = CreateServiceWithCaPack(eventHub);
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("oldname\\file.txt", new PackFile("file.txt", new MemorySource([1])));
            pfs.AddContainer(container, true);

            pfs.RenameDirectory(container, "oldname", "newname");

            Assert.That(container.FindFile("oldname\\file.txt"), Is.Null);
            Assert.That(container.FindFile("newname\\file.txt"), Is.Not.Null);
            eventHub.Verify(m => m.PublishGlobalEvent(It.IsAny<PackFileContainerFolderRenamedEvent>()), Times.Once);
        }

        [Test]
        public void RenameDirectory_EmptyName_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            pfs.AddContainer(container, true);

            Assert.Throws<Exception>(() => pfs.RenameDirectory(container, "folder", ""));
        }

        [Test]
        public void RenameDirectory_CaPack_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var caPack = pfs.GetAllPackfileContainers().First();

            Assert.Throws<Exception>(() => pfs.RenameDirectory(caPack, "folder", "new"));
        }

        [Test]
        public void FindFile_FindsAcrossContainers()
        {
            var pfs = CreateServiceWithCaPack();
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("data\\file.txt", new PackFile("file.txt", new MemorySource([1, 2])));
            pfs.AddContainer(container, true);

            var result = pfs.FindFile("data\\file.txt");
            Assert.That(result, Is.Not.Null);
            Assert.That(result.Name, Is.EqualTo("file.txt"));
        }

        [Test]
        public void FindFile_ReturnsNullForMissing()
        {
            var pfs = CreateServiceWithCaPack();
            var result = pfs.FindFile("nonexistent\\file.txt");
            Assert.That(result, Is.Null);
        }

        [Test]
        public void FindFile_SpecificContainer_OnlySearchesThat()
        {
            var pfs = CreateServiceWithCaPack();
            var container1 = PackFileServiceTestHelper.CreatePackFile("Pack1", "path1");
            container1.AddOrUpdateFile("file.txt", new PackFile("file.txt", new MemorySource([1])));
            pfs.AddContainer(container1);

            var container2 = PackFileServiceTestHelper.CreatePackFile("Pack2", "path2");
            pfs.AddContainer(container2);

            var found = pfs.FindFile("file.txt", container2);
            Assert.That(found, Is.Null);

            var foundInCorrect = pfs.FindFile("file.txt", container1);
            Assert.That(foundInCorrect, Is.Not.Null);
        }

        [Test]
        public void FindFile_LaterContainerTakesPriority()
        {
            var pfs = CreateServiceWithCaPack();
            var container1 = PackFileServiceTestHelper.CreatePackFile("Pack1", "path1");
            container1.AddOrUpdateFile("file.txt", new PackFile("file.txt", new MemorySource([1])));
            pfs.AddContainer(container1);

            var container2 = PackFileServiceTestHelper.CreatePackFile("Pack2", "path2");
            container2.AddOrUpdateFile("file.txt", new PackFile("file.txt", new MemorySource([2])));
            pfs.AddContainer(container2);

            var result = pfs.FindFile("file.txt");
            Assert.That(result!.DataSource.ReadData(), Is.EqualTo(new byte[] { 2 }));
        }

        [Test]
        public void FindAllWithExtention_SearchesAllContainers()
        {
            var pfs = CreateServiceWithCaPack();
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("a.txt", new PackFile("a.txt", new MemorySource([1])));
            container.AddOrUpdateFile("b.txt", new PackFile("b.txt", new MemorySource([2])));
            container.AddOrUpdateFile("c.bin", new PackFile("c.bin", new MemorySource([3])));
            pfs.AddContainer(container, true);

            var results = pfs.FindAllWithExtention(".txt");
            Assert.That(results.Count, Is.EqualTo(2));
        }

        [Test]
        public void FindAllWithExtention_SpecificContainer()
        {
            var pfs = CreateServiceWithCaPack();
            var container1 = PackFileServiceTestHelper.CreatePackFile("Pack1", "path1");
            container1.AddOrUpdateFile("a.txt", new PackFile("a.txt", new MemorySource([1])));
            pfs.AddContainer(container1);

            var container2 = PackFileServiceTestHelper.CreatePackFile("Pack2", "path2");
            container2.AddOrUpdateFile("b.txt", new PackFile("b.txt", new MemorySource([2])));
            pfs.AddContainer(container2);

            var results = pfs.FindAllWithExtention(".txt", container1);
            Assert.That(results.Count, Is.EqualTo(1));
        }

        [Test]
        public void GetFullPath_ReturnsPath()
        {
            var pfs = CreateServiceWithCaPack();
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("folder\\file.txt", new PackFile("file.txt", new MemorySource([1])));
            pfs.AddContainer(container, true);

            var file = container.FindFile("folder\\file.txt")!;
            var path = pfs.GetFullPath(file);
            Assert.That(path, Is.EqualTo("folder\\file.txt"));
        }

        // A mod's tech skeleton often has the same file name as a vanilla skeleton
        static (PackFileService Pfs, PackFile VanillaFile, PackFile ModFile, IPackFileContainer Mod) CreateSameNameInTwoPacks()
        {
            var pfs = CreateService();
            var ca = PackFileServiceTestHelper.CreateGamePack("CaPack", "ca_path");
            var vanillaFile = new PackFile("foo01.anim", new MemorySource([1]));
            ca.AddOrUpdateFile("animations\\skeletons\\foo01.anim", vanillaFile);
            pfs.AddContainer(ca);

            var mod = PackFileServiceTestHelper.CreatePackFile("Mod", "mod_path");
            var modFile = new PackFile("foo01.anim", new MemorySource([2]));
            mod.AddOrUpdateFile("variantmeshes\\foo\\tech\\foo01.anim", modFile);
            pfs.AddContainer(mod, true);
            return (pfs, vanillaFile, modFile, mod);
        }

        [Test]
        public void GetFullPath_SameNameInEarlierContainer_ReturnsOwnPath()
        {
            var (pfs, vanillaFile, modFile, _) = CreateSameNameInTwoPacks();

            Assert.That(pfs.GetFullPath(modFile), Is.EqualTo("variantmeshes\\foo\\tech\\foo01.anim"));
            Assert.That(pfs.GetFullPath(vanillaFile), Is.EqualTo("animations\\skeletons\\foo01.anim"));
        }

        [Test]
        public void TryGetFullPath_DeletedFile_DoesNotFindTheOtherOneWithItsName()
        {
            var (pfs, _, modFile, mod) = CreateSameNameInTwoPacks();

            pfs.DeleteFile(mod, modFile);

            Assert.That(pfs.TryGetFullPath(modFile), Is.Null);
            Assert.That(pfs.GetPackFileContainer(modFile), Is.Null);
        }

        [Test]
        public void GetPackFileContainer_SameNameInEarlierContainer_ReturnsOwningContainer()
        {
            var (pfs, _, modFile, mod) = CreateSameNameInTwoPacks();

            Assert.That(pfs.GetPackFileContainer(modFile), Is.EqualTo(mod));
        }

        [Test]
        public void GetFullPath_UnknownFile_Throws()
        {
            var pfs = CreateServiceWithCaPack();
            var unknownFile = new PackFile("unknown.txt", new MemorySource([1]));

            Assert.Throws<Exception>(() => pfs.GetFullPath(unknownFile));
        }

        [Test]
        public void GetPackFileContainer_ReturnsCorrectContainer()
        {
            var pfs = CreateServiceWithCaPack();
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("file.txt", new PackFile("file.txt", new MemorySource([1])));
            pfs.AddContainer(container, true);

            var file = container.FindFile("file.txt")!;
            var result = pfs.GetPackFileContainer(file);
            Assert.That(result, Is.EqualTo(container));
        }

        [Test]
        public void GetPackFileContainer_UnknownFile_ReturnsNull()
        {
            var pfs = CreateServiceWithCaPack();
            var unknownFile = new PackFile("unknown.txt", new MemorySource([1]));

            var result = pfs.GetPackFileContainer(unknownFile);
            Assert.That(result, Is.Null);
        }

        [Test]
        public void SaveFile_UpdatesFileData()
        {
            var eventHub = new Mock<IGlobalEventHub>();
            var pfs = CreateServiceWithCaPack(eventHub);
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            container.AddOrUpdateFile("file.txt", new PackFile("file.txt", new MemorySource([1, 2, 3])));
            pfs.AddContainer(container, true);

            var file = container.FindFile("file.txt")!;
            pfs.SaveFile(file, [4, 5, 6]);

            Assert.That(file.DataSource.ReadData(), Is.EqualTo(new byte[] { 4, 5, 6 }));
            eventHub.Verify(m => m.PublishGlobalEvent(It.IsAny<PackFileContainerFilesUpdatedEvent>()), Times.Once);
            eventHub.Verify(m => m.PublishGlobalEvent(It.IsAny<PackFileSavedEvent>()), Times.Once);
        }

        [Test]
        public void RenamingOrMovingOntoATakenPath_ThrowsAndChangesNothing()
        {
            var pfs = CreateServiceWithCaPack();
            var container = PackFileServiceTestHelper.CreatePackFile("Custom", "path");
            string[] paths = ["a\\1.txt", "a\\2.txt", "b\\1.txt", "root.txt"];
            foreach (var path in paths)
                container.AddOrUpdateFile(path, new PackFile(Path.GetFileName(path), new MemorySource([1])));
            pfs.AddContainer(container, true);
            var before = paths.Select(container.FindFile).ToList();

            Assert.Throws<PackPathTakenException>(() => pfs.RenameFile(container, container.FindFile("a\\1.txt")!, "2.txt"));
            Assert.Throws<PackPathTakenException>(() => pfs.RenameFile(container, container.FindFile("root.txt")!, "a"));
            Assert.Throws<PackPathTakenException>(() => pfs.MoveFile(container, container.FindFile("a\\1.txt")!, "b"));
            Assert.Throws<PackPathTakenException>(() => pfs.RenameDirectory(container, "a", "b"));

            Assert.That(paths.Select(container.FindFile), Is.EqualTo(before));
        }

        [Test]
        public void MountVirtualContainer_ReadOnlyAndHiddenTransientHaveCorrectLookupAndLifecycle()
        {
            var events = new Mock<IGlobalEventHub>();
            var pfs = CreateService(events);
            var file = PackFile.CreateFromBytes("model.rigid_model_v2", [1, 2, 3]);
            var reference = pfs.MountVirtualContainer(new VirtualPackFileContainerOptions(
                "Dawn of War IV — REFERENCE", PackFileContainerType.ExternalReference, true, true,
                [new NewPackFileEntry("Meshes", file)]));
            var transient = pfs.MountVirtualContainer(new VirtualPackFileContainerOptions(
                "DOW4 transient", PackFileContainerType.Transient, true, false,
                [new NewPackFileEntry("d4-transient", PackFile.CreateFromBytes("generated.rigid_model_v2", [4, 5, 6]))]));

            Assert.That(reference.ContainerType, Is.EqualTo(PackFileContainerType.ExternalReference));
            Assert.That(reference.IsReadOnly, Is.True);
            Assert.That(reference.IsCaPackFile, Is.False);
            Assert.That(((IPackFileContainerPresentation)reference).ShowInFileExplorer, Is.True);
            Assert.That(((IPackFileContainerPresentation)transient).ShowInFileExplorer, Is.False);
            Assert.That(pfs.GetFullPath(file, reference), Is.EqualTo(@"meshes\model.rigid_model_v2"));
            Assert.That(pfs.GetPackFileContainer(file), Is.EqualTo(reference));
            Assert.That(pfs.GetActiveContainer(), Is.Null);

            pfs.UnmountVirtualContainer(reference);
            pfs.UnmountVirtualContainer(transient);

            Assert.That(pfs.GetAllPackfileContainers(), Is.Empty);
            events.Verify(x => x.PublishGlobalEvent(It.IsAny<PackFileContainerRemovedEvent>()), Times.Exactly(2));
        }

        [Test]
        public void VirtualContainer_RejectsWritesAndInvalidOrDuplicatePathsBeforeMount()
        {
            var pfs = CreateService();
            var file = PackFile.CreateFromBytes("source.txt", [1]);
            var container = pfs.MountVirtualContainer(new VirtualPackFileContainerOptions(
                "Read only", PackFileContainerType.ExternalReference, true, true,
                [new NewPackFileEntry("folder", file)]));

            Assert.Throws<Exception>(() => pfs.AddFilesToPack(container, [new NewPackFileEntry("folder", PackFile.CreateFromBytes("other.txt", [2]))]));
            Assert.Throws<Exception>(() => pfs.SaveFile(file, [3]));
            Assert.That(file.DataSource.ReadData(), Is.EqualTo(new byte[] { 1 }));
            pfs.UnmountVirtualContainer(container);

            Assert.Throws<InvalidDataException>(() => pfs.MountVirtualContainer(new VirtualPackFileContainerOptions(
                "Traversal", PackFileContainerType.ExternalReference, true, true,
                [new NewPackFileEntry("..\\outside", PackFile.CreateFromBytes("escape.txt", [4]))])));
            Assert.Throws<InvalidDataException>(() => pfs.MountVirtualContainer(new VirtualPackFileContainerOptions(
                "Duplicate", PackFileContainerType.ExternalReference, true, true,
                [new NewPackFileEntry("same", PackFile.CreateFromBytes("file.txt", [1])),
                 new NewPackFileEntry("same", PackFile.CreateFromBytes("file.txt", [2]))])));
        }
    }
}
