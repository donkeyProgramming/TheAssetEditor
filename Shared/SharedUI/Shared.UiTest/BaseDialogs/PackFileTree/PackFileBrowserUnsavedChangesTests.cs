using System.IO;
using System.Text;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.TestUtility;
using Shared.Ui.BaseDialogs.PackFileTree;

namespace Shared.UiTest.BaseDialogs.PackFileTree
{
    [TestFixture(PackFileContainerType.SystemFolder)]
    [TestFixture(PackFileContainerType.Normal)]
    internal class PackFileBrowserUnsavedChangesTests(PackFileContainerType containerType) : PackFileTreeTestBase
    {
        private static readonly Dictionary<string, Action<IPackFileService, IPackFileContainer>> s_actions = new()
        {
            ["add a file"] = (service, container) => service.AddFilesToPack(container, [File("units", "bow.dds", "bow")]),
            ["add a folder"] = (service, container) => service.AddFilesToPack(container, [File("new\\sub", "a.txt", "a")]),
            ["replace a file"] = (service, container) => service.AddFilesToPack(container, [File("units", "sword.dds", "newer sword")]),
            ["delete a file"] = (service, container) => service.DeleteFile(container, container.FindFile("units\\sword.dds")!),
            ["delete a folder"] = (service, container) => service.DeleteFolder(container, "units"),
            ["rename a file"] = (service, container) => service.RenameFile(container, container.FindFile("units\\sword.dds")!, "blade.dds"),
            ["rename a folder"] = (service, container) => service.RenameDirectory(container, "units\\deep", "deeper"),
            ["move a file"] = (service, container) => service.MoveFile(container, container.FindFile("root.txt")!, "units"),
        };

        private string _folder = null!;
        private string _recycleBin = null!;
        private IPackFileContainer _container = null!;
        private PackFileBrowserViewModel _tree = null!;

        private static IEnumerable<string> Actions => s_actions.Keys;

        [SetUp]
        public void OpenContainer()
        {
            _folder = Path.Combine(Path.GetTempPath(), "TreeMarks_" + Guid.NewGuid().ToString("N"));
            _recycleBin = _folder + "_bin";
            Directory.CreateDirectory(_folder);
            Directory.CreateDirectory(_recycleBin);

            _container = containerType == PackFileContainerType.SystemFolder
                ? PackFileServiceTestHelper.OpenProject(_folder, FileSystemTestHelper.CreateWithRecycleBin(_recycleBin).Object)
                : PackFileServiceTestHelper.CreatePackFile("mod");
            _packFileService.AddContainer(_container);
            _packFileService.SetEditablePack(_container);
            _tree = PackFileBrowser();
            _packFileService.AddFilesToPack(_container, [File("units", "Sword.dds", "sword"), File("units\\deep", "axe.dds", "axe"), File("", "root.txt", "root")]);
            _packFileService.SavePackContainer(_container, _folder + ".pack", createBackup: false);
            Assert.That(Marked(), Is.Empty);
        }

        [TearDown]
        public void CloseContainer()
        {
            _tree.Dispose();
            _packFileService.UnloadPackContainer(_container);
            Directory.Delete(_folder, true);
            Directory.Delete(_recycleBin, true);
            System.IO.File.Delete(_folder + ".pack");
        }

        private static NewPackFileEntry File(string folder, string name, string content) => new(folder, PackFile.CreateFromASCII(name, content));

        // The root is ""
        private string[] Marked()
        {
            var marked = _tree.Files.Single().EnumerateAllNodesDepthFirst().Where(x => x.UnsavedChanged).Select(x => x.GetFullPath()).Order().ToArray();
            // It decides whether closing AssetEditor asks about unsaved changes
            Assert.That(_tree.Files.Single().UnsavedChanges.HasChanges, Is.EqualTo(marked.Length > 0));
            return marked;
        }

        private void Record(string action)
        {
            using (_history.Record(action))
                s_actions[action](_packFileService, _container);
        }

        [TestCaseSource(nameof(Actions))]
        public void Undo_clears_the_marks_and_Redo_sets_them_again(string action)
        {
            Record(action);
            var marked = Marked();
            Assert.That(marked, Does.Contain(""));

            _history.Undo();
            Assert.That(Marked(), Is.Empty);

            _history.Redo();
            Assert.That(Marked(), Is.EqualTo(marked));
        }

        [TestCaseSource(nameof(Actions))]
        public void Undo_keeps_the_marks_of_another_change(string action)
        {
            _packFileService.SaveFile(_container.FindFile("units\\deep\\axe.dds")!, Encoding.ASCII.GetBytes("sharper axe"));
            Record(action);

            _history.Undo();

            Assert.That(Marked(), Is.EqualTo(new[] { "", "units", "units\\deep", "units\\deep\\axe.dds" }));
        }

        [Test]
        public void Changing_back_by_hand_clears_the_marks()
        {
            _packFileService.RenameDirectory(_container, "units", "armoury");
            _packFileService.RenameDirectory(_container, "armoury\\deep", "deeper");
            _packFileService.RenameDirectory(_container, "armoury\\deeper", "deep");
            Assert.That(Marked(), Is.EqualTo(new[] { "", "armoury", "armoury\\deep" }));

            _packFileService.RenameDirectory(_container, "armoury", "units");
            Assert.That(Marked(), Is.Empty);
        }

        // It is only in the tree, as a pack has only files
        [Test]
        public void An_empty_folder_marks_nothing()
        {
            _packFileService.CreateFolder(_container, "new");
            _packFileService.RenameDirectory(_container, "new", "newer");
            Assert.That(Marked(), Is.Empty);

            _packFileService.DeleteFolder(_container, "newer");
            Assert.That(Marked(), Is.Empty);
        }
    }
}
