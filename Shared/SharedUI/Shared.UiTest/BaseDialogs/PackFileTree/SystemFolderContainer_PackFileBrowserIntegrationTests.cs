// Integration tests for SystemFolderContainer + PackFileBrowserViewModel.
//
// Validates that the tree view stays in sync with the container and the file system
// across all mutation scenarios:
//   - Copying files from another pack into the SystemFolderContainer
//   - Adding/deleting/renaming files and folders via the application (PackFileService)
//   - Adding/deleting/renaming files and folders externally on disk (FileSystemWatcher)
//   - Saving the container to a .pack file and reloading it
//
// Each test asserts three things:
//   1. Container state (in-memory _fileList)
//   2. Disk state (actual files on the filesystem)
//   3. Tree view state (PackFileBrowserViewModel nodes)

using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Serialization;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.TestUtility;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;
using Shared.UiTest.BaseDialogs.PackFileTree.Utility;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace Shared.UiTest.BaseDialogs.PackFileTree
{
    [TestFixture]
    internal class SystemFolderContainer_PackFileBrowserIntegrationTests
    {
        private readonly string _inputPackFileKarl = PathHelper.GetDataFolder("Data\\Karl_and_celestialgeneral_Pack");

        private AssetEditorTestRunner _runner = null!;
        private IPackFileService _packFileService = null!;
        private PackFileBrowserViewModel _viewModel = null!;
        private string _tempDir = null!;
        private string _recycleBin = null!;
        private IFileSystemAccess _fileSystemAccess = null!;
        private SystemFolderContainer _container = null!;
        private Mock<IFileSystemWatcher> _mockWatcher = null!;
        private RootTreeNode _rootNode = null!;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([]);
            _runner.PackFileService.AllowPacksWithoutGameFiles();
            _packFileService = _runner.PackFileService;

            // As the main window creates its file tree
            _viewModel = _runner.ServiceProvider.GetRequiredService<PackFileTreeViewFactory>()
                .Create(ContextMenuType.MainApplication, showCaFiles: true, showFoldersOnly: false);

            _tempDir = Path.Combine(Path.GetTempPath(), "SysFolderBrowserInteg_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _recycleBin = _tempDir + "_bin";
            Directory.CreateDirectory(_recycleBin);
            _fileSystemAccess = FileSystemTestHelper.CreateWithRecycleBin(_recycleBin).Object;
        }

        [TearDown]
        public void TearDown()
        {
            _viewModel.Dispose();
            _container?.Dispose();
            _runner.Dispose();
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
            if (Directory.Exists(_recycleBin))
                Directory.Delete(_recycleBin, true);
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 1: Load Karl pack, copy files into SystemFolderContainer, verify
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step01_LoadKarlPack_CopyToSystemFolderContainer_VerifyTreeAndDisk()
        {
            // Load Karl pack as source
            var karlContainer = _runner.LoadFolderPackFile(_inputPackFileKarl);

            // Create the SystemFolderContainer
            CreateSystemFolderContainer();

            // Copy a selection of files from Karl into the SystemFolderContainer
            var filesToCopy = new[]
            {
                @"animations\skeletons\humanoid01.anim",
                @"animations\skeletons\humanoid01.bone_inv_trans_mats",
                @"variantmeshes\wh_variantmodels\hu1\emp\emp_karl_franz\emp_karl_franz.rigid_model_v2"
            };

            var newFileEntries = new List<NewPackFileEntry>();
            foreach (var filePath in filesToCopy)
            {
                var sourceFile = karlContainer.FindFile(filePath);
                Assert.That(sourceFile, Is.Not.Null, $"Source file '{filePath}' must exist in Karl pack");

                var data = sourceFile!.DataSource.ReadData();
                var directory = Path.GetDirectoryName(filePath)!.Replace('/', '\\');
                var newFile = new PackFile(sourceFile.Name, new MemorySource(data));
                newFileEntries.Add(new NewPackFileEntry(directory, newFile));
            }

            _packFileService.AddFilesToPack(_container, newFileEntries);

            // Verify container state
            Assert.That(_container.GetFileCount(), Is.EqualTo(3));
            foreach (var filePath in filesToCopy)
                Assert.That(_container.ContainsFile(filePath), Is.True, $"Container should contain '{filePath}'");

            // Verify disk state
            foreach (var filePath in filesToCopy)
            {
                var diskPath = Path.Combine(_tempDir, filePath);
                Assert.That(File.Exists(diskPath), Is.True, $"File should exist on disk: '{diskPath}'");
            }

            // Verify tree view
            VerifyTreeNodeExists(@"animations\skeletons\humanoid01.anim");
            VerifyTreeNodeExists(@"animations\skeletons\humanoid01.bone_inv_trans_mats");
            VerifyTreeNodeExists(@"variantmeshes\wh_variantmodels\hu1\emp\emp_karl_franz\emp_karl_franz.rigid_model_v2");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 2: Add a file on disk (external)
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step02_AddFileOnDisk_VerifyTreeAndContainer()
        {
            CreateSystemFolderContainer();
            SeedFile(@"models\unit.txt", "unit data");

            // Simulate external file creation on disk
            var newFilePath = Path.Combine(_tempDir, "scripts", "campaign.lua");
            Directory.CreateDirectory(Path.GetDirectoryName(newFilePath)!);
            File.WriteAllText(newFilePath, "-- campaign script");

            // Raise watcher event
            _mockWatcher.Raise(w => w.Created += null, new FileSystemEventArgs(WatcherChangeTypes.Created, Path.Combine(_tempDir, "scripts"), "campaign.lua"));
            _container.ProcessPendingEvents(null);

            // Verify container
            Assert.That(_container.ContainsFile(@"scripts\campaign.lua"), Is.True);
            Assert.That(_container.GetFileCount(), Is.EqualTo(2));

            // Verify tree view
            VerifyTreeNodeExists(@"scripts\campaign.lua");
            VerifyTreeNodeExists(@"models\unit.txt");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 3: Add a file in the application
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step03_AddFileInApplication_VerifyTreeAndDisk()
        {
            CreateSystemFolderContainer();
            SeedFile(@"existing.txt", "existing");

            // Add file through PackFileService
            var newFile = PackFile.CreateFromASCII("newfile.bin", "binary content here");
            _packFileService.AddFilesToPack(_container, [new NewPackFileEntry(@"data\subfolder", newFile)]);

            // Verify container
            Assert.That(_container.ContainsFile(@"data\subfolder\newfile.bin"), Is.True);
            Assert.That(_container.GetFileCount(), Is.EqualTo(2));

            // Verify disk
            var diskPath = Path.Combine(_tempDir, "data", "subfolder", "newfile.bin");
            Assert.That(File.Exists(diskPath), Is.True);

            // Verify tree view
            VerifyTreeNodeExists(@"data\subfolder\newfile.bin");
            VerifyTreeNodeExists(@"existing.txt");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 4: Add a folder with content on disk (external)
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step04_AddFolderWithContentOnDisk_VerifyTreeAndContainer()
        {
            CreateSystemFolderContainer();
            SeedFile(@"base.txt", "base");

            // Create a folder with multiple files on disk
            var newFolder = Path.Combine(_tempDir, "imported_textures");
            Directory.CreateDirectory(newFolder);
            File.WriteAllText(Path.Combine(newFolder, "diffuse.dds"), "diffuse tex");
            File.WriteAllText(Path.Combine(newFolder, "normal.dds"), "normal tex");

            // Watcher fires a Created event for the directory
            _mockWatcher.Raise(w => w.Created += null, new FileSystemEventArgs(WatcherChangeTypes.Created, _tempDir, "imported_textures"));
            _container.ProcessPendingEvents(null);

            // Verify container
            Assert.That(_container.ContainsFile(@"imported_textures\diffuse.dds"), Is.True);
            Assert.That(_container.ContainsFile(@"imported_textures\normal.dds"), Is.True);
            Assert.That(_container.GetFileCount(), Is.EqualTo(3));

            // Verify tree view
            VerifyTreeNodeExists(@"imported_textures\diffuse.dds");
            VerifyTreeNodeExists(@"imported_textures\normal.dds");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 5: Add a folder with content in the application
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step05_AddFolderWithContentInApplication_VerifyTreeAndDisk()
        {
            CreateSystemFolderContainer();
            SeedFile(@"root.txt", "root");

            // Add multiple files to a new folder via the service
            var file1 = PackFile.CreateFromASCII("model.rmv2", "mesh data");
            var file2 = PackFile.CreateFromASCII("texture.dds", "tex data");
            _packFileService.AddFilesToPack(_container, [
                new NewPackFileEntry(@"units\empire", file1),
                new NewPackFileEntry(@"units\empire", file2)
            ]);

            // Verify container
            Assert.That(_container.ContainsFile(@"units\empire\model.rmv2"), Is.True);
            Assert.That(_container.ContainsFile(@"units\empire\texture.dds"), Is.True);
            Assert.That(_container.GetFileCount(), Is.EqualTo(3));

            // Verify disk
            Assert.That(File.Exists(Path.Combine(_tempDir, "units", "empire", "model.rmv2")), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempDir, "units", "empire", "texture.dds")), Is.True);

            // Verify tree view
            VerifyTreeNodeExists(@"units\empire\model.rmv2");
            VerifyTreeNodeExists(@"units\empire\texture.dds");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 6: Delete a file on disk (external)
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step06_DeleteFileOnDisk_VerifyTreeAndContainer()
        {
            CreateSystemFolderContainer();
            SeedFile(@"scripts\main.lua", "main");
            SeedFile(@"scripts\utils.lua", "utils");

            // Delete on disk
            File.Delete(Path.Combine(_tempDir, "scripts", "main.lua"));

            // Raise watcher event
            _mockWatcher.Raise(w => w.Deleted += null, new FileSystemEventArgs(WatcherChangeTypes.Deleted, Path.Combine(_tempDir, "scripts"), "main.lua"));
            _container.ProcessPendingEvents(null);

            // Verify container
            Assert.That(_container.ContainsFile(@"scripts\main.lua"), Is.False);
            Assert.That(_container.ContainsFile(@"scripts\utils.lua"), Is.True);
            Assert.That(_container.GetFileCount(), Is.EqualTo(1));

            // Verify tree view
            VerifyTreeNodeDoesNotExist(@"scripts\main.lua");
            VerifyTreeNodeExists(@"scripts\utils.lua");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 7: Delete a file in the application
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step07_DeleteFileInApplication_VerifyTreeAndDisk()
        {
            CreateSystemFolderContainer();
            SeedFile(@"data\config.xml", "config");
            SeedFile(@"data\values.xml", "values");

            // Delete via PackFileService
            var fileToDelete = _container.FindFile(@"data\config.xml")!;
            _packFileService.DeleteFile(_container, fileToDelete);

            // Verify container
            Assert.That(_container.ContainsFile(@"data\config.xml"), Is.False);
            Assert.That(_container.ContainsFile(@"data\values.xml"), Is.True);
            Assert.That(_container.GetFileCount(), Is.EqualTo(1));

            // Verify disk
            Assert.That(File.Exists(Path.Combine(_tempDir, "data", "config.xml")), Is.False);
            Assert.That(File.Exists(Path.Combine(_tempDir, "data", "values.xml")), Is.True);

            // Verify tree view
            VerifyTreeNodeDoesNotExist(@"data\config.xml");
            VerifyTreeNodeExists(@"data\values.xml");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 8: Delete a folder with content on disk (external)
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step08_DeleteFolderOnDisk_VerifyTreeAndContainer()
        {
            CreateSystemFolderContainer();
            SeedFile(@"keep.txt", "keep");
            SeedFile(@"units\a.txt", "a");
            SeedFile(@"units\b.txt", "b");

            // Delete folder from disk
            Directory.Delete(Path.Combine(_tempDir, "units"), true);

            // Watcher fires a single Deleted event for the folder
            _mockWatcher.Raise(w => w.Deleted += null, new FileSystemEventArgs(WatcherChangeTypes.Deleted, _tempDir, "units"));
            _container.ProcessPendingEvents(null);

            // Verify container
            Assert.That(_container.ContainsFile(@"units\a.txt"), Is.False);
            Assert.That(_container.ContainsFile(@"units\b.txt"), Is.False);
            Assert.That(_container.ContainsFile(@"keep.txt"), Is.True);
            Assert.That(_container.GetFileCount(), Is.EqualTo(1));

            // Verify tree view
            VerifyTreeNodeDoesNotExist(@"units\a.txt");
            VerifyTreeNodeDoesNotExist(@"units\b.txt");
            VerifyTreeNodeExists(@"keep.txt");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 9: Delete a folder with content in the application
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step09_DeleteFolderInApplication_VerifyTreeAndDisk()
        {
            CreateSystemFolderContainer();
            SeedFile(@"keep.txt", "keep");
            SeedFile(@"units\file1.bin", "f1");
            SeedFile(@"units\empire\file2.bin", "f2");

            // Delete folder via PackFileService
            _packFileService.DeleteFolder(_container, "units");

            // Verify container
            Assert.That(_container.ContainsFile(@"units\file1.bin"), Is.False);
            Assert.That(_container.ContainsFile(@"units\empire\file2.bin"), Is.False);
            Assert.That(_container.ContainsFile(@"keep.txt"), Is.True);
            Assert.That(_container.GetFileCount(), Is.EqualTo(1));

            // Verify disk
            Assert.That(Directory.Exists(Path.Combine(_tempDir, "units")), Is.False);
            Assert.That(File.Exists(Path.Combine(_tempDir, "keep.txt")), Is.True);

            // Verify tree view
            VerifyTreeNodeDoesNotExist(@"units");
            VerifyTreeNodeExists(@"keep.txt");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 10: Rename a folder on disk (external)
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step10_RenameFolderOnDisk_VerifyTreeAndContainer()
        {
            CreateSystemFolderContainer();
            SeedFile(@"myfolder\data.bin", "data");
            SeedFile(@"myfolder\info.txt", "info");

            // Rename on disk
            Directory.Move(Path.Combine(_tempDir, "myfolder"), Path.Combine(_tempDir, "renamed_folder"));

            // Watcher fires a Renamed event for the folder
            var args = new RenamedEventArgs(WatcherChangeTypes.Renamed, _tempDir, "renamed_folder", "myfolder");
            _mockWatcher.Raise(w => w.Renamed += null, args);
            _container.ProcessPendingEvents(null);

            // Verify container
            Assert.That(_container.ContainsFile(@"myfolder\data.bin"), Is.False);
            Assert.That(_container.ContainsFile(@"myfolder\info.txt"), Is.False);
            Assert.That(_container.ContainsFile(@"renamed_folder\data.bin"), Is.True);
            Assert.That(_container.ContainsFile(@"renamed_folder\info.txt"), Is.True);

            // Verify tree view
            VerifyTreeNodeDoesNotExist(@"myfolder\data.bin");
            VerifyTreeNodeExists(@"renamed_folder\data.bin");
            VerifyTreeNodeExists(@"renamed_folder\info.txt");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 11: Rename a folder in the application
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step11_RenameFolderInApplication_VerifyTreeAndDisk()
        {
            CreateSystemFolderContainer();
            SeedFile(@"original\alpha.txt", "alpha");
            SeedFile(@"original\beta.txt", "beta");

            // Rename via PackFileService
            _packFileService.RenameDirectory(_container, "original", "updated");

            // Verify container
            Assert.That(_container.ContainsFile(@"original\alpha.txt"), Is.False);
            Assert.That(_container.ContainsFile(@"updated\alpha.txt"), Is.True);
            Assert.That(_container.ContainsFile(@"updated\beta.txt"), Is.True);

            // Verify disk
            Assert.That(Directory.Exists(Path.Combine(_tempDir, "original")), Is.False);
            Assert.That(File.Exists(Path.Combine(_tempDir, "updated", "alpha.txt")), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempDir, "updated", "beta.txt")), Is.True);

            // Verify tree view — folder renamed event updates tree
            var renamedNode = PackFileBrowserViewModelTestHelper.GetFromPath(_rootNode, "updated");
            Assert.That(renamedNode, Is.Not.Null, "Renamed folder should appear in tree");
            VerifyTreeNodeDoesNotExist(@"original");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 12: Rename a file on disk (external)
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step12_RenameFileOnDisk_VerifyTreeAndContainer()
        {
            CreateSystemFolderContainer();
            SeedFile(@"assets\model.rmv2", "mesh");

            // Rename on disk
            File.Move(Path.Combine(_tempDir, "assets", "model.rmv2"), Path.Combine(_tempDir, "assets", "model_v2.rmv2"));

            // Watcher fires a Renamed event for the file
            var args = new RenamedEventArgs(WatcherChangeTypes.Renamed, Path.Combine(_tempDir, "assets"), "model_v2.rmv2", "model.rmv2");
            _mockWatcher.Raise(w => w.Renamed += null, args);
            _container.ProcessPendingEvents(null);

            // Verify container
            Assert.That(_container.ContainsFile(@"assets\model.rmv2"), Is.False);
            Assert.That(_container.ContainsFile(@"assets\model_v2.rmv2"), Is.True);

            // Verify tree view
            VerifyTreeNodeDoesNotExist(@"assets\model.rmv2");
            VerifyTreeNodeExists(@"assets\model_v2.rmv2");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 13: Rename a file in the application
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step13_RenameFileInApplication_VerifyTreeAndDisk()
        {
            CreateSystemFolderContainer();
            SeedFile(@"textures\diffuse.dds", "tex data");

            // Rename via PackFileService
            var file = _container.FindFile(@"textures\diffuse.dds")!;
            _packFileService.RenameFile(_container, file, "albedo.dds");

            // Verify container
            Assert.That(_container.ContainsFile(@"textures\diffuse.dds"), Is.False);
            Assert.That(_container.ContainsFile(@"textures\albedo.dds"), Is.True);

            // Verify disk
            Assert.That(File.Exists(Path.Combine(_tempDir, "textures", "diffuse.dds")), Is.False);
            Assert.That(File.Exists(Path.Combine(_tempDir, "textures", "albedo.dds")), Is.True);

            // Verify tree view — FilesUpdatedEvent renames the node
            var renamedNode = PackFileBrowserViewModelTestHelper.GetFromPath(_rootNode, @"textures\albedo.dds");
            Assert.That(renamedNode, Is.Not.Null, "Renamed file should appear in tree");
            Assert.That(renamedNode!.Name, Is.EqualTo("albedo.dds"));
            VerifyTreeNodeDoesNotExist(@"textures\diffuse.dds");
        }

        // ──────────────────────────────────────────────────────────────────────
        // Step 14: Save the SystemFolderContainer as .pack, reload and verify
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void Step14_SaveToPack_ReloadAndVerify()
        {
            CreateSystemFolderContainer();
            SeedFile(@"animations\idle.anim", "anim data");
            SeedFile(@"models\hero.rmv2", "mesh data");
            SeedFile(@"textures\skin.dds", "tex data");
            _container.PackFileSettings.EnablePackFileCorruptionDetection = false;

            // Save to .pack
            var packPath = Path.Combine(_tempDir, "output.pack");
            _packFileService.SavePackContainer(_container, packPath, false);

            Assert.That(File.Exists(packPath), Is.True);

            // Load the saved pack and verify
            using var fs = File.OpenRead(packPath);
            using var reader = new BinaryReader(fs);
            var loaded = PackFileSerializerLoader.Load(packPath, fs.Length, reader, new CaPackDuplicateFileResolver(), _container.PackFileSettings.Game);

            Assert.That(loaded.GetFileCount(), Is.EqualTo(3));
            Assert.That(loaded.FindFile(@"animations\idle.anim"), Is.Not.Null);
            Assert.That(loaded.FindFile(@"models\hero.rmv2"), Is.Not.Null);
            Assert.That(loaded.FindFile(@"textures\skin.dds"), Is.Not.Null);

            // Verify data integrity
            var animFile = loaded.FindFile(@"animations\idle.anim")!;
            var animData = animFile.DataSource.ReadData();
            Assert.That(System.Text.Encoding.ASCII.GetString(animData), Is.EqualTo("anim data"));
        }

        // ──────────────────────────────────────────────────────────────────────
        // B1 — Duplicate filenames in different folders. Renaming / moving /
        // deleting one of two identically-named files must affect ONLY the
        // intended file on disk, in the container and in the tree. Exposes the
        // GetFullPath name-fallback and reference-identity issues.
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void B1_DuplicateFileNames_RenameOne_OnlyTargetAffected()
        {
            CreateSystemFolderContainer();
            SeedFile(@"folderA\data.bin", "AAA");
            SeedFile(@"folderB\data.bin", "BBB");

            // Rename folderA\data.bin -> folderA\data_a.bin
            var target = _container.FindFile(@"folderA\data.bin")!;
            _packFileService.RenameFile(_container, target, "data_a.bin");

            // Container: only folderA changed; folderB intact
            Assert.That(_container.ContainsFile(@"folderA\data.bin"), Is.False);
            Assert.That(_container.ContainsFile(@"folderA\data_a.bin"), Is.True);
            Assert.That(_container.ContainsFile(@"folderB\data.bin"), Is.True);

            // Disk
            Assert.That(File.Exists(Path.Combine(_tempDir, "folderA", "data_a.bin")), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempDir, "folderA", "data.bin")), Is.False);
            Assert.That(File.Exists(Path.Combine(_tempDir, "folderB", "data.bin")), Is.True);

            // Content integrity — folderB still holds "BBB", renamed file still holds "AAA"
            Assert.That(System.Text.Encoding.ASCII.GetString(_container.FindFile(@"folderB\data.bin")!.DataSource.ReadData()), Is.EqualTo("BBB"));
            Assert.That(System.Text.Encoding.ASCII.GetString(_container.FindFile(@"folderA\data_a.bin")!.DataSource.ReadData()), Is.EqualTo("AAA"));

            // Tree: correct nodes
            VerifyTreeNodeExists(@"foldera\data_a.bin");
            VerifyTreeNodeDoesNotExist(@"foldera\data.bin");
            VerifyTreeNodeExists(@"folderb\data.bin");
        }

        [Test]
        public void B1_DuplicateFileNames_MoveOne_OnlyTargetAffected()
        {
            CreateSystemFolderContainer();
            SeedFile(@"folderA\data.bin", "AAA");
            SeedFile(@"folderB\data.bin", "BBB");

            // Move folderB\data.bin -> folderC\ (a third folder; folderA still holds a
            // file named data.bin, so a name-based resolution would pick the wrong one).
            var target = _container.FindFile(@"folderB\data.bin")!;
            _packFileService.MoveFile(_container, target, "folderC");

            // Container
            Assert.That(_container.ContainsFile(@"folderB\data.bin"), Is.False);
            Assert.That(_container.ContainsFile(@"folderC\data.bin"), Is.True);
            Assert.That(_container.ContainsFile(@"folderA\data.bin"), Is.True);

            // The file now in folderC\data.bin must be the moved one (BBB); folderA keeps AAA
            Assert.That(System.Text.Encoding.ASCII.GetString(_container.FindFile(@"folderC\data.bin")!.DataSource.ReadData()), Is.EqualTo("BBB"));
            Assert.That(System.Text.Encoding.ASCII.GetString(_container.FindFile(@"folderA\data.bin")!.DataSource.ReadData()), Is.EqualTo("AAA"));

            // Disk
            Assert.That(File.Exists(Path.Combine(_tempDir, "folderB", "data.bin")), Is.False);
            Assert.That(File.Exists(Path.Combine(_tempDir, "folderC", "data.bin")), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempDir, "folderA", "data.bin")), Is.True);

            // Tree — node must appear under folderC, not duplicated under folderA
            VerifyTreeNodeExists(@"folderc\data.bin");
            VerifyTreeNodeExists(@"foldera\data.bin");
            VerifyTreeNodeDoesNotExist(@"folderb\data.bin");
        }

        [Test]
        public void B1_DuplicateFileNames_DeleteOne_OnlyTargetRemoved()
        {
            CreateSystemFolderContainer();
            SeedFile(@"folderA\data.bin", "AAA");
            SeedFile(@"folderB\data.bin", "BBB");

            // Delete folderA\data.bin
            var target = _container.FindFile(@"folderA\data.bin")!;
            _packFileService.DeleteFile(_container, target);

            // Container
            Assert.That(_container.ContainsFile(@"folderA\data.bin"), Is.False);
            Assert.That(_container.ContainsFile(@"folderB\data.bin"), Is.True);

            // Disk
            Assert.That(File.Exists(Path.Combine(_tempDir, "folderA", "data.bin")), Is.False);
            Assert.That(File.Exists(Path.Combine(_tempDir, "folderB", "data.bin")), Is.True);

            // Tree
            VerifyTreeNodeDoesNotExist(@"foldera\data.bin");
            VerifyTreeNodeExists(@"folderb\data.bin");
        }

        // ──────────────────────────────────────────────────────────────────────
        // B3 — Reference identity: rename the same file twice in a row (no refresh
        // between operations). The tree must end with a single, openable node.
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void B3_RenameFileTwice_TreeHasSingleNode()
        {
            CreateSystemFolderContainer();
            SeedFile(@"docs\a.txt", "data");

            var file = _container.FindFile(@"docs\a.txt")!;
            _packFileService.RenameFile(_container, file, "b.txt");
            // Re-use the SAME PackFile reference for the second rename (identity must survive).
            _packFileService.RenameFile(_container, file, "c.txt");

            // Container + disk
            Assert.That(_container.ContainsFile(@"docs\a.txt"), Is.False);
            Assert.That(_container.ContainsFile(@"docs\b.txt"), Is.False);
            Assert.That(_container.ContainsFile(@"docs\c.txt"), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempDir, "docs", "c.txt")), Is.True);

            // Tree: single node named c.txt, no leftovers
            var node = PackFileBrowserViewModelTestHelper.GetFromPath(_rootNode, @"docs\c.txt");
            Assert.That(node, Is.Not.Null);
            Assert.That(node!.Name, Is.EqualTo("c.txt"));
            VerifyTreeNodeDoesNotExist(@"docs\a.txt");
            VerifyTreeNodeDoesNotExist(@"docs\b.txt");
        }

        // ──────────────────────────────────────────────────────────────────────
        // B4 — Reference identity: move a file, then immediately operate on it
        // again (rename) using the same reference. Both must succeed.
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void B4_MoveThenRename_SameReference_StaysConsistent()
        {
            CreateSystemFolderContainer();
            SeedFile(@"models\hero.rmv2", "mesh");

            var file = _container.FindFile(@"models\hero.rmv2")!;
            _packFileService.MoveFile(_container, file, "textures");
            // Operate again on the same reference without re-fetching.
            _packFileService.RenameFile(_container, file, "hero_v2.rmv2");

            // Container + disk
            Assert.That(_container.ContainsFile(@"models\hero.rmv2"), Is.False);
            Assert.That(_container.ContainsFile(@"textures\hero_v2.rmv2"), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempDir, "textures", "hero_v2.rmv2")), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempDir, "models", "hero.rmv2")), Is.False);

            // Tree
            VerifyTreeNodeExists(@"textures\hero_v2.rmv2");
            VerifyTreeNodeDoesNotExist(@"models\hero.rmv2");
        }

        // ──────────────────────────────────────────────────────────────────────
        // B5 — Copy a file from another pack into the folder container, then
        // rename the just-copied file. Tree, disk and container stay in sync.
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void B5_CopyFromOtherPack_ThenRename_StaysConsistent()
        {
            CreateSystemFolderContainer();
            SeedFile(@"placeholder.txt", "placeholder");

            // Build a source pack with one file
            var source = PackFileServiceTestHelper.CreatePackFile("source", "source.pack");
            source.AddOrUpdateFile(@"scripts\copied.lua", new PackFile("copied.lua", new MemorySource("lua content"u8.ToArray())));
            _packFileService.AddContainer(source);

            // Copy into the folder container
            _packFileService.CopyFileFromOtherPackFile(source, @"scripts\copied.lua", _container);

            Assert.That(_container.ContainsFile(@"scripts\copied.lua"), Is.True);
            VerifyTreeNodeExists(@"scripts\copied.lua");

            // Rename the copied file using the reference stored in the container
            var copied = _container.FindFile(@"scripts\copied.lua")!;
            _packFileService.RenameFile(_container, copied, "renamed.lua");

            Assert.That(_container.ContainsFile(@"scripts\copied.lua"), Is.False);
            Assert.That(_container.ContainsFile(@"scripts\renamed.lua"), Is.True);
            Assert.That(File.Exists(Path.Combine(_tempDir, "scripts", "renamed.lua")), Is.True);

            VerifyTreeNodeExists(@"scripts\renamed.lua");
            VerifyTreeNodeDoesNotExist(@"scripts\copied.lua");
        }

        // ──────────────────────────────────────────────────────────────────────
        // B9 — Mixed create + delete arriving in the same external (watcher) batch.
        // Both changes must be reflected in the tree.
        // ──────────────────────────────────────────────────────────────────────

        [Test]
        public void B9_ExternalMixedCreateAndDelete_InSameBatch_TreeUpdated()
        {
            CreateSystemFolderContainer();
            SeedFile(@"keep.txt", "keep");
            SeedFile(@"remove.txt", "remove");

            // On disk: delete one, create another
            File.Delete(Path.Combine(_tempDir, "remove.txt"));
            var addedPath = Path.Combine(_tempDir, "added.txt");
            File.WriteAllText(addedPath, "added");

            // Both events in the same debounce batch
            _mockWatcher.Raise(w => w.Deleted += null, new FileSystemEventArgs(WatcherChangeTypes.Deleted, _tempDir, "remove.txt"));
            _mockWatcher.Raise(w => w.Created += null, new FileSystemEventArgs(WatcherChangeTypes.Created, _tempDir, "added.txt"));
            _container.ProcessPendingEvents(null);

            // Container
            Assert.That(_container.ContainsFile("remove.txt"), Is.False);
            Assert.That(_container.ContainsFile("added.txt"), Is.True);
            Assert.That(_container.ContainsFile("keep.txt"), Is.True);

            // Tree
            VerifyTreeNodeDoesNotExist(@"remove.txt");
            VerifyTreeNodeExists(@"added.txt");
            VerifyTreeNodeExists(@"keep.txt");
        }

        [Test]
        public void ExternalFileCreatedAndDeletedAgain_LeavesNothingMarkedUnsaved()
        {
            CreateSystemFolderContainer();
            SeedFile(@"units\sword.txt", "sword");
            var axePath = Path.Combine(_tempDir, "units", "axe.txt");

            File.WriteAllText(axePath, "axe");
            _mockWatcher.Raise(w => w.Created += null, new FileSystemEventArgs(WatcherChangeTypes.Created, _tempDir, @"units\axe.txt"));
            _container.ProcessPendingEvents(null);
            Assert.That(_rootNode.UnsavedChanged, Is.True);

            File.Delete(axePath);
            _mockWatcher.Raise(w => w.Deleted += null, new FileSystemEventArgs(WatcherChangeTypes.Deleted, _tempDir, @"units\axe.txt"));
            _container.ProcessPendingEvents(null);
            Assert.That(_rootNode.UnsavedChanges.HasChanges, Is.False);
        }

        // ──────────────────────────────────────────────────────────────────────
        // Helpers
        // ──────────────────────────────────────────────────────────────────────

        private void CreateSystemFolderContainer()
        {
            _mockWatcher = new Mock<IFileSystemWatcher>();
            _container = new SystemFolderContainer(AssetEditorProjectFileService.GetDefaultPath(_tempDir), _runner.ServiceProvider.GetRequiredService<ApplicationSettingsService>().CurrentSettings.CurrentGame, _fileSystemAccess, _mockWatcher.Object);
            _packFileService.AddContainer(_container);
            _packFileService.SetEditablePack(_container);

            _rootNode = _viewModel.Files.First(x => x.Owner == _container);
        }

        /// <summary>
        /// Creates a file on disk AND in the container's tracking (by re-creating the container).
        /// This simulates files that already exist when the container is opened.
        /// </summary>
        private void SeedFile(string relativePath, string content)
        {
            var absolutePath = Path.Combine(_tempDir, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
            File.WriteAllText(absolutePath, content);

            // If container already exists, dispose and recreate with new files
            if (_container != null)
            {
                // Unload and dispose the old container (unloading doesn't dispose it). It gets a watcher of its own
                // so later raises only reach the new one
                _packFileService.UnloadPackContainer(_container);
                _container.Dispose();

                _mockWatcher = new Mock<IFileSystemWatcher>();
                _container = PackFileServiceTestHelper.OpenProject(_tempDir, _fileSystemAccess, _mockWatcher.Object);
                _packFileService.AddContainer(_container);
                _packFileService.SetEditablePack(_container);
                _rootNode = _viewModel.Files.First(x => x.Owner == _container);
            }
        }

        private void VerifyTreeNodeExists(string path)
        {
            var node = PackFileBrowserViewModelTestHelper.GetFromPath(_rootNode, path);
            Assert.That(node, Is.Not.Null, $"Tree node should exist at path: '{path}'");
        }

        private void VerifyTreeNodeDoesNotExist(string path)
        {
            var node = PackFileBrowserViewModelTestHelper.GetFromPath(_rootNode, path);
            Assert.That(node, Is.Null, $"Tree node should NOT exist at path: '{path}'");
        }
    }
}
