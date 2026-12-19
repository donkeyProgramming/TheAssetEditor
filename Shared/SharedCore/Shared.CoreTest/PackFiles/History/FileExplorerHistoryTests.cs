using System.Text;
using Moq;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.History;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.TestUtility;

namespace Shared.CoreTest.PackFiles.History
{
    [TestFixture(PackFileContainerType.SystemFolder)]
    [TestFixture(PackFileContainerType.Normal)]
    internal class FileExplorerHistoryTests(PackFileContainerType containerType)
    {
        private string _projectFolder = null!;
        private string _recycleBin = null!;
        private Mock<IFileSystemAccess> _fileSystem = null!;
        private GlobalEventHub _eventHub = null!;
        private PackFileService _packFileService = null!;
        private FileExplorerHistory _history = null!;
        private IPackFileContainer _container = null!;

        private bool IsProject => containerType == PackFileContainerType.SystemFolder;

        [SetUp]
        public void Setup()
        {
            _projectFolder = Path.Combine(Path.GetTempPath(), "FileExplorerHistory_" + Guid.NewGuid().ToString("N"));
            _recycleBin = _projectFolder + "_bin";
            Directory.CreateDirectory(_projectFolder);
            Directory.CreateDirectory(_recycleBin);
            _fileSystem = FileSystemTestHelper.CreateWithRecycleBin(_recycleBin);

            var scopeRepository = new Mock<IScopeRepository>();
            scopeRepository.Setup(x => x.GetRequiredServiceRootScope<IEventHub>()).Returns(new Mock<IEventHub>().Object);
            scopeRepository.Setup(x => x.GetEditorHandles()).Returns([]);
            _eventHub = new GlobalEventHub(new ScopedEventHubs(scopeRepository.Object));
            _packFileService = PackFileServiceTestHelper.Create(_eventHub, enforceGameFilesMustBeLoaded: false);
            _history = PackFileServiceTestHelper.CreateHistory(_packFileService, _eventHub);

            _container = IsProject
                ? PackFileServiceTestHelper.OpenProject(_projectFolder, _fileSystem.Object)
                : PackFileServiceTestHelper.CreatePackFile("mod", Path.Combine(_projectFolder, "mod.pack"));
            _packFileService.AddContainer(_container);
            _packFileService.AddFilesToPack(_container, [File("units", "Sword.dds", "sword"), File("units\\deep", "axe.dds", "axe"), File("", "root.txt", "root")]);
        }

        [TearDown]
        public void TearDown()
        {
            _packFileService.UnloadPackContainer(_container);
            _eventHub.Dispose();
            Directory.Delete(_projectFolder, true);
            Directory.Delete(_recycleBin, true);
        }

        private static NewPackFileEntry File(string folder, string name, string content) => new(folder, PackFile.CreateFromASCII(name, content));

        private PackFile Find(string path) => _container.FindFile(path)!;

        private string[] Contents()
        {
            var contents = _container.GetAllFiles()
                .Select(x => $"{Path.Combine(Path.GetDirectoryName(x.Key)!, x.Value.Name)}={Encoding.ASCII.GetString(x.Value.DataSource.ReadData())}")
                .Order().ToArray();
            if (IsProject)
            {
                var onDisk = Directory.GetFiles(_projectFolder, "*", SearchOption.AllDirectories)
                    .Select(x => Path.GetRelativePath(_projectFolder, x).ToLowerInvariant())
                    .Where(x => x.StartsWith('.') == false && AssetEditorProjectFile.HasProjectFileName(x) == false);
                Assert.That(onDisk, Is.EquivalentTo(_container.GetAllFiles().Keys));
            }
            return contents;
        }

        private void Record(Action action, string folder = "", string description = "step")
        {
            using (_history.Record(description, folder))
                action();
        }

        private void Save() => _packFileService.SavePackContainer(_container, _recycleBin + "\\saved.pack", createBackup: false);

        // Greyed out, and it does nothing if it is run all the same
        private void AssertUndoIsBlocked()
        {
            var before = Contents();
            Assert.That(_history.CanUndo, Is.False);

            _history.Undo();

            Assert.That(Contents(), Is.EqualTo(before));
            Assert.That(_history.UndoDescription, Is.EqualTo("step"));
        }

        // Undone and redone twice, as each time gives the Recycle Bin a new item
        private void AssertUndoesAndRedoes(Action action, string folder = "")
        {
            var before = Contents();
            Record(action, folder);
            var after = Contents();
            Assert.That(after, Is.Not.EqualTo(before));

            for (var i = 0; i < 2; i++)
            {
                _history.Undo();
                Assert.That(Contents(), Is.EqualTo(before));
                Assert.That((_history.CanUndo, _history.CanRedo), Is.EqualTo((false, true)));

                _history.Redo();
                Assert.That(Contents(), Is.EqualTo(after));
                Assert.That((_history.CanUndo, _history.CanRedo), Is.EqualTo((true, false)));
            }
        }

        [Test]
        public void A_deleted_file() => AssertUndoesAndRedoes(() => _packFileService.DeleteFile(_container, Find("units\\sword.dds")));

        [Test]
        public void A_deleted_file_comes_back_as_the_same_one()
        {
            var file = Find("units\\sword.dds");
            Record(() => _packFileService.DeleteFile(_container, file));

            _history.Undo();

            Assert.That(Find("units\\sword.dds"), Is.SameAs(file));
        }

        [Test]
        public void A_deleted_folder() => AssertUndoesAndRedoes(() => _packFileService.DeleteFolder(_container, "units"));

        [Test]
        public void A_renamed_file_gets_its_capitals_back() =>
            AssertUndoesAndRedoes(() => _packFileService.RenameFile(_container, Find("units\\sword.dds"), "blade.dds"));

        [Test]
        public void A_file_renamed_to_lower_case() =>
            AssertUndoesAndRedoes(() => _packFileService.RenameFile(_container, Find("units\\sword.dds"), "sword.dds"));

        [Test]
        public void A_renamed_folder() => AssertUndoesAndRedoes(() => _packFileService.RenameDirectory(_container, "units\\deep", "deeper"));

        [TestCase("root.txt", "units")]
        [TestCase("units\\sword.dds", "")]
        [TestCase("units\\sword.dds", "somewhere\\new")]
        public void A_moved_file(string path, string folder) => AssertUndoesAndRedoes(() => _packFileService.MoveFile(_container, Find(path), folder));

        [Test]
        public void A_file_moved_over_another()
        {
            _packFileService.AddFilesToPack(_container, [File("", "sword.dds", "other sword")]);

            AssertUndoesAndRedoes(() => _packFileService.MoveFile(_container, Find("sword.dds"), "units", replaceFile: true));
        }

        [Test]
        public void Added_files_some_of_which_replace_others() => AssertUndoesAndRedoes(() => _packFileService.AddFilesToPack(_container,
            [File("units", "sword.dds", "new sword"), File("units", "shield.dds", "shield"), File("new\\folder", "a.txt", "a"), File("new", "b.txt", "b")]));

        [Test]
        public void The_same_file_added_twice_in_one_step() => AssertUndoesAndRedoes(() =>
        {
            _packFileService.AddFilesToPack(_container, [File("new", "a.txt", "first")]);
            _packFileService.AddFilesToPack(_container, [File("new", "a.txt", "second")]);
        });

        [Test]
        public void A_copied_file()
        {
            var source = PackFileServiceTestHelper.CreatePackFile("other", "other.pack");
            source.AddOrUpdateFile("units\\sword.dds", PackFile.CreateFromASCII("Sword.dds", "copied"));
            source.AddOrUpdateFile("copied\\bow.dds", PackFile.CreateFromASCII("bow.dds", "bow"));

            AssertUndoesAndRedoes(() =>
            {
                _packFileService.CopyFileFromOtherPackFile(source, "units\\sword.dds", _container);
                _packFileService.CopyFileFromOtherPackFile(source, "copied\\bow.dds", _container);
            });
        }

        [Test]
        public void New_folders_are_taken_out_whole_but_not_the_one_the_action_was_used_on()
        {
            var removedFolders = new List<string>();
            _eventHub.Register<PackFileContainerFolderRemovedEvent>(this, x => removedFolders.Add(x.Folder));
            Record(() => _packFileService.AddFilesToPack(_container, [File("opened\\new\\sub", "a.txt", "a"), File("opened\\new", "b.txt", "b")]), "opened");

            _history.Undo();

            Assert.That(removedFolders, Is.EqualTo(new[] { "opened\\new" }));
            Assert.That(Contents(), Has.Length.EqualTo(3));
        }

        [Test]
        public void A_created_folder_comes_and_goes()
        {
            var events = new List<string>();
            _eventHub.Register<PackFileContainerFolderAddedEvent>(this, x => events.Add("+" + x.Folder));
            _eventHub.Register<PackFileContainerFolderRemovedEvent>(this, x => events.Add("-" + x.Folder));

            Record(() => _packFileService.CreateFolder(_container, "units\\empty"));
            _history.Undo();
            _history.Redo();

            Assert.That(events, Is.EqualTo(new[] { "+units\\empty", "-units\\empty", "+units\\empty" }));
        }

        [Test]
        public void Steps_undo_in_reverse_and_a_new_one_clears_redo()
        {
            var before = Contents();
            Record(() => _packFileService.CreateFolder(_container, "new"));
            Record(() => _packFileService.AddFilesToPack(_container, [File("new", "a.txt", "a")]), "new");
            Record(() => _packFileService.RenameFile(_container, Find("new\\a.txt"), "b.txt"));
            Record(() => _packFileService.DeleteFolder(_container, "new"));

            while (_history.CanUndo)
                _history.Undo();
            Assert.That(Contents(), Is.EqualTo(before));

            _history.Redo();
            Record(() => _packFileService.DeleteFile(_container, Find("root.txt")));
            Assert.That(_history.CanRedo, Is.False);
        }

        [Test]
        public void A_blocked_redo_also_blocks_the_ones_after_it()
        {
            Record(() => _packFileService.DeleteFile(_container, Find("root.txt")));
            Record(() => _packFileService.DeleteFolder(_container, "units"));
            _history.Undo();
            _history.Undo();
            _packFileService.RenameFile(_container, Find("root.txt"), "moved.txt");
            var before = Contents();
            Assert.That(_history.CanRedo, Is.False);

            _history.Redo();
            Assert.That(Contents(), Is.EqualTo(before));

            _packFileService.RenameFile(_container, Find("moved.txt"), "root.txt");
            _history.Redo();
            _history.Redo();
            Assert.That(_container.GetFileCount(), Is.Zero);
        }

        [Test]
        public void A_blocked_undo_leaves_the_ones_to_redo()
        {
            Record(() => _packFileService.AddFilesToPack(_container, [File("new", "a.txt", "a")]));
            Record(() => _packFileService.DeleteFile(_container, Find("root.txt")));
            _history.Undo();
            _packFileService.AddFilesToPack(_container, [File("new", "mine.txt", "mine")]);
            Assert.That((_history.CanUndo, _history.CanRedo), Is.EqualTo((false, true)));

            _history.Redo();
            Assert.That(_container.ContainsFile("root.txt"), Is.False);
        }

        [Test]
        public void A_random_mix_of_steps_goes_back_and_forth([Range(1, 20)] int seed)
        {
            var random = new Random(seed);
            string[] folders = ["", "units", "units\\deep", "new", "new\\sub", "other"];
            string[] names = ["Sword.dds", "axe.dds", "a.txt", "B.txt"];
            T Pick<T>(IReadOnlyList<T> from) => from[random.Next(from.Count)];
            NewPackFileEntry RandomFile() => File(Pick(folders), Pick(names), random.Next().ToString());

            void RandomStep()
            {
                var files = _container.GetAllFiles().Values.ToList();
                var filled = folders.Where(x => x != "" && _container.GetAllFiles().Keys.Any(y => y.StartsWith(x + "\\"))).ToList();
                switch (random.Next(6))
                {
                    case 0 when files.Count > 0:
                        _packFileService.DeleteFile(_container, Pick(files));
                        break;
                    case 1 when filled.Count > 0:
                        _packFileService.DeleteFolder(_container, Pick(filled));
                        break;
                    case 2 when files.Count > 0:
                        _packFileService.RenameFile(_container, Pick(files), Pick(names));
                        break;
                    case 3 when filled.Count > 0:
                        _packFileService.RenameDirectory(_container, Pick(filled), Pick(new[] { "new", "other", "deep", "sub" }));
                        break;
                    case 4 when files.Count > 0:
                        _packFileService.MoveFile(_container, Pick(files), Pick([.. filled, ""]), replaceFile: true);
                        break;
                    default:
                        _packFileService.AddFilesToPack(_container, Enumerable.Range(0, 4).Select(_ => RandomFile()).DistinctBy(x => $"{x.DirectoyPath}\\{x.PackFile.Name}").ToList());
                        break;
                }
            }

            var states = new List<string[]> { Contents() };
            for (var i = 0; i < 40; i++)
            {
                try
                {
                    Record(() =>
                    {
                        for (var changes = random.Next(1, 4); changes > 0; changes--)
                            RandomStep();
                    });
                }
                catch (Exception exception) when (exception is PackPathTakenException or IOException)
                {
                }

                if (!Contents().SequenceEqual(states[^1]))
                    states.Add(Contents());
            }

            for (var round = 0; round < 2; round++)
            {
                foreach (var state in Enumerable.Reverse(states).Skip(1))
                    UndoTo(state);
                foreach (var state in states.Skip(1))
                    RedoTo(state);
            }

            // A step that ended where it started has no state of its own
            void UndoTo(string[] state)
            {
                do
                    _history.Undo();
                while (_history.CanUndo && !Contents().SequenceEqual(state));
                Assert.That(Contents(), Is.EqualTo(state));
            }

            void RedoTo(string[] state)
            {
                do
                    _history.Redo();
                while (_history.CanRedo && !Contents().SequenceEqual(state));
                Assert.That(Contents(), Is.EqualTo(state));
            }
        }

        [Test]
        public void A_folder_added_deleted_and_added_again_in_one_step_goes_back_and_forth()
        {
            var before = Contents();
            Record(() =>
            {
                _packFileService.AddFilesToPack(_container, [File("new", "a.txt", "a")]);
                _packFileService.DeleteFolder(_container, "new");
                _packFileService.AddFilesToPack(_container, [File("new", "b.txt", "b")]);
            });
            var after = Contents();

            _history.Undo();
            Assert.That(Contents(), Is.EqualTo(before));
            _history.Redo();
            Assert.That(Contents(), Is.EqualTo(after));
            _history.Undo();
            Assert.That(Contents(), Is.EqualTo(before));
        }

        [Test]
        public void Nothing_changed_is_no_step()
        {
            using (_history.Record("step"))
                _packFileService.RenameFile(_container, Find("units\\sword.dds"), "Sword.dds");

            Assert.That(_history.CanUndo, Is.False);
        }

        [Test]
        public void A_step_recorded_inside_another_is_part_of_it()
        {
            var before = Contents();
            using (_history.Record("outer"))
            {
                using (_history.Record("inner"))
                    _packFileService.DeleteFile(_container, Find("root.txt"));
                _packFileService.DeleteFolder(_container, "units");
            }

            Assert.That(_history.UndoDescription, Is.EqualTo("outer"));
            _history.Undo();
            Assert.That(Contents(), Is.EqualTo(before));
            Assert.That(_history.CanUndo, Is.False);
        }

        [Test]
        public void Changes_made_elsewhere_are_not_recorded()
        {
            _packFileService.DeleteFile(_container, Find("root.txt"));

            Assert.That(_history.CanUndo, Is.False);
        }

        [TestCase("root.txt")]
        [TestCase("root.txt\\a.txt")]
        public void A_taken_path_blocks_a_step_until_it_is_free(string path)
        {
            Record(() => _packFileService.DeleteFile(_container, Find("root.txt")));
            _packFileService.AddFilesToPack(_container, [File(Path.GetDirectoryName(path)!, Path.GetFileName(path), "newer")]);
            AssertUndoIsBlocked();

            _packFileService.MoveFile(_container, Find(path), "units");
            if (IsProject && path.Contains('\\'))
                Directory.Delete(Path.Combine(_projectFolder, "root.txt"));
            _history.Undo();
            Assert.That(Encoding.ASCII.GetString(Find("root.txt").DataSource.ReadData()), Is.EqualTo("root"));
        }

        [Test]
        public void Files_from_elsewhere_in_a_new_folder_block_its_step_until_they_are_out()
        {
            Record(() => _packFileService.AddFilesToPack(_container, [File("new", "a.txt", "a")]));
            _packFileService.AddFilesToPack(_container, [File("new", "mine.txt", "mine")]);
            AssertUndoIsBlocked();

            _packFileService.MoveFile(_container, Find("new\\mine.txt"), "units");
            _history.Undo();
            Assert.That(_container.ContainsFile("new\\a.txt"), Is.False);
            Assert.That(_container.ContainsFile("units\\mine.txt"), Is.True);
        }

        [TestCase("created")]
        [TestCase("imported")]
        public void Untracked_files_in_a_new_folder_block_its_step_until_they_are_out(string folder)
        {
            if (!IsProject)
                Assert.Ignore("Only projects have files that AssetEditor doesn't show");
            Record(() =>
            {
                if (folder == "created")
                    _packFileService.CreateFolder(_container, folder);
                else
                    _packFileService.AddFilesToPack(_container, [File(folder, "a.txt", "a")]);
            });
            var untracked = Path.Combine(_projectFolder, folder, "untracked.psd");
            Directory.CreateDirectory(Path.GetDirectoryName(untracked)!);
            System.IO.File.WriteAllText(untracked, "untracked");
            Assert.That(_history.CanUndo, Is.False);
            _history.Undo();
            Assert.That(untracked, Does.Exist);

            System.IO.File.Delete(untracked);
            _history.Undo();
            Assert.That(Path.GetDirectoryName(untracked), Does.Not.Exist);
        }

        [Test]
        public void An_untracked_file_at_the_path_blocks_a_step()
        {
            if (!IsProject)
                Assert.Ignore("Only projects have files that AssetEditor doesn't show");
            Record(() => _packFileService.RenameFile(_container, Find("root.txt"), "renamed.txt"));
            var untracked = Path.Combine(_projectFolder, "root.txt");
            System.IO.File.WriteAllText(untracked, "untracked");
            Assert.That(_history.CanUndo, Is.False);

            System.IO.File.Delete(untracked);
            Assert.That(_history.CanUndo, Is.True);
        }

        [Test]
        public void One_blocked_change_blocks_the_whole_step()
        {
            Record(() => _packFileService.AddFilesToPack(_container, [File("units", "shield.dds", "shield"), File("units", "bow.dds", "bow")]));
            _history.Undo();
            _packFileService.AddFilesToPack(_container, [File("units", "bow.dds", "mine")]);
            var before = Contents();
            Assert.That(_history.CanRedo, Is.False);

            _history.Redo();
            Assert.That(Contents(), Is.EqualTo(before));
        }

        [Test]
        public void A_deleted_folder_with_untracked_files_goes_back_and_forth()
        {
            if (!IsProject)
                Assert.Ignore("Only projects have files that AssetEditor doesn't show");
            var untracked = Path.Combine(_projectFolder, "units", "untracked.psd");
            System.IO.File.WriteAllText(untracked, "untracked");
            Record(() => _packFileService.DeleteFolder(_container, "units"));
            Assert.That(untracked, Does.Not.Exist);

            _history.Undo();
            Assert.That(untracked, Does.Exist);
            _history.Redo();
            Assert.That(untracked, Does.Not.Exist);
        }

        [TestCase("delete", true, "units\\deep\\axe.dds")]
        [TestCase("rename", false, "units\\blade.dds")]
        [TestCase("rename folder", false, "armoury\\deep\\axe.dds")]
        [TestCase("replace", false, "units\\sword.dds")]
        [TestCase("replace", true, "units\\sword.dds")]
        [TestCase("import", false, "new\\sub\\a.txt")]
        public void A_file_open_in_another_program_blocks_a_step_until_it_is_closed(string action, bool isRedo, string openFile)
        {
            if (!IsProject)
                Assert.Ignore("A pack's files aren't on disk");
            Record(() =>
            {
                if (action == "delete")
                    _packFileService.DeleteFolder(_container, "units");
                else if (action == "rename")
                    _packFileService.RenameFile(_container, Find("units\\sword.dds"), "blade.dds");
                else if (action == "rename folder")
                    _packFileService.RenameDirectory(_container, "units", "armoury");
                else if (action == "replace")
                    _packFileService.AddFilesToPack(_container, [File("units", "sword.dds", "newer")]);
                else
                    _packFileService.AddFilesToPack(_container, [File("new\\sub", "a.txt", "a")]);
            });
            var after = Contents();
            if (isRedo)
                _history.Undo();
            var before = Contents();

            // Windows refuses to move a folder with an open file in it, even one that others may delete
            using (System.IO.File.Open(Path.Combine(_projectFolder, openFile), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                Assert.That((_history.CanUndo, _history.CanRedo), Is.EqualTo((false, false)));
                if (isRedo)
                    _history.Redo();
                else
                    _history.Undo();
            }
            Assert.That(Contents(), Is.EqualTo(before));
            Assert.That((_history.CanUndo, _history.CanRedo), Is.EqualTo((!isRedo, isRedo)));

            if (isRedo)
                _history.Redo();
            else
                _history.Undo();
            Assert.That(Contents(), isRedo ? Is.EqualTo(after) : Is.Not.EqualTo(after));
        }

        // Windows refuses, though nothing seemed to be in the way
        [Test]
        public void A_step_that_fails_changes_nothing_and_is_blocked_until_something_changes()
        {
            if (!IsProject)
                Assert.Ignore("Nothing can fail in a pack, as only its list of files changes");
            Record(() =>
            {
                _packFileService.RenameFile(_container, Find("units\\sword.dds"), "blade.dds");
                _packFileService.DeleteFile(_container, Find("root.txt"));
            });
            _fileSystem.Setup(x => x.FileMove(It.IsAny<string>(), It.Is<string>(y => y.EndsWith("sword.dds")))).Throws(new IOException("refused"));
            var before = Contents();
            Assert.That(_history.CanUndo, Is.True);

            _history.Undo();

            Assert.That(Contents(), Is.EqualTo(before));
            AssertUndoIsBlocked();

            _packFileService.RenameFile(_container, Find("units\\deep\\axe.dds"), "hatchet.dds");
            Assert.That(_history.CanUndo, Is.True);
        }

        [Test]
        public void An_import_that_fails_part_way_can_be_undone()
        {
            var before = Contents();
            var unreadableSource = new Mock<IDataSource>();
            unreadableSource.Setup(x => x.ReadData()).Throws(new IOException("locked"));
            // A pack reads the files when it is saved, and refuses a file without a name before it adds any
            var broken = new PackFile(IsProject ? "broken.txt" : " ", unreadableSource.Object);

            Assert.That(() => Record(() => _packFileService.AddFilesToPack(_container,
                [File("units", "shield.dds", "shield"), File("units", "sword.dds", "newer"), new NewPackFileEntry("units", broken), File("units\\deep", "axe.dds", "newer")])), Throws.Exception);

            Assert.That(_history.CanUndo, Is.EqualTo(IsProject));
            _history.Undo();
            Assert.That(Contents(), Is.EqualTo(before));
        }

        [Test]
        public void Closing_drops_the_steps()
        {
            Record(() => _packFileService.DeleteFile(_container, Find("root.txt")));

            _packFileService.UnloadPackContainer(_container);

            Assert.That(_history.CanUndo, Is.False);
        }

        [Test]
        public void Saving_drops_the_steps_of_a_pack_but_not_of_a_project()
        {
            Record(() => _packFileService.DeleteFile(_container, Find("root.txt")));
            _history.Undo();
            Record(() => _packFileService.DeleteFolder(_container, "units"));

            Save();

            Assert.That(_history.CanUndo, Is.EqualTo(IsProject));
        }

        [Test]
        public void A_step_whose_item_is_gone_from_the_Recycle_Bin_is_left_out([Values] bool isRestoredInWindows)
        {
            if (!IsProject)
                Assert.Ignore("Only projects use the Recycle Bin");
            Record(() => _packFileService.RenameFile(_container, Find("units\\sword.dds"), "blade.dds"), description: "rename");
            Record(() => _packFileService.DeleteFile(_container, Find("root.txt")), description: "delete");
            System.IO.File.Delete(Path.Combine(_recycleBin, "0"));
            if (isRestoredInWindows)
                _packFileService.AddFilesToPack(_container, [File("", "root.txt", "root")]);
            Assert.That(_history.UndoDescription, Is.EqualTo("rename"));

            _history.Undo();

            Assert.That(_container.ContainsFile("units\\sword.dds"), Is.True);
            Assert.That(_container.ContainsFile("root.txt"), Is.EqualTo(isRestoredInWindows));
            Assert.That((_history.CanUndo, _history.UndoDescription), Is.EqualTo((false, (string?)null)));
            _history.Redo();
            Assert.That(_container.ContainsFile("units\\blade.dds"), Is.True);
        }

        [Test]
        public void A_step_whose_file_was_deleted_elsewhere_is_left_out()
        {
            Record(() => _packFileService.DeleteFile(_container, Find("root.txt")), description: "delete");
            Record(() => _packFileService.AddFilesToPack(_container, [File("units", "bow.dds", "bow")]), description: "add");
            Record(() => _packFileService.RenameFile(_container, Find("units\\sword.dds"), "blade.dds"), description: "rename");
            _packFileService.DeleteFile(_container, Find("units\\bow.dds"));
            _packFileService.DeleteFile(_container, Find("units\\blade.dds"));

            Assert.That((_history.CanUndo, _history.UndoDescription), Is.EqualTo((true, "delete")));
            _history.Undo();
            Assert.That(_container.ContainsFile("root.txt"), Is.True);
            Assert.That(_history.CanUndo, Is.False);
        }

        [Test]
        public void Undoing_everything_leaves_nothing_changed()
        {
            Save();
            Record(() => _packFileService.AddFilesToPack(_container, [File("units", "sword.dds", "newer sword"), File("new", "a.txt", "a")]));
            Record(() => _packFileService.RenameFile(_container, Find("root.txt"), "renamed.txt"));
            Record(() => _packFileService.RenameDirectory(_container, "units", "armoury"));
            Record(() => _packFileService.MoveFile(_container, Find("renamed.txt"), "armoury\\deep"));
            Record(() => _packFileService.DeleteFolder(_container, "armoury"));
            Assert.That(_packFileService.HasUnsavedChanges(_container), Is.EqualTo(!IsProject), "a project's changes are on disk");

            while (_history.CanUndo)
                _history.Undo();

            Assert.That(_packFileService.GetChangedPaths(_container), Is.Empty);
            Assert.That(_packFileService.HasUnsavedChanges(_container), Is.False);
            _history.Redo();
            Assert.That(_packFileService.GetChangedPaths(_container), Is.EquivalentTo(new[] { "units\\sword.dds", "new\\a.txt" }));
            Assert.That(_packFileService.HasUnsavedChanges(_container), Is.EqualTo(!IsProject));
        }

        [Test]
        public void Undoing_leaves_another_change_changed()
        {
            Save();
            _packFileService.SetEditablePack(_container);
            _packFileService.SaveFile(Find("units\\sword.dds"), Encoding.ASCII.GetBytes("sharper"));
            Record(() => _packFileService.RenameDirectory(_container, "units", "armoury"));
            Record(() => _packFileService.DeleteFolder(_container, "armoury"));

            _history.Undo();
            _history.Undo();

            Assert.That(_packFileService.GetChangedPaths(_container), Is.EqualTo(new[] { "units\\sword.dds" }));
        }

        [Test]
        public void Without_a_Recycle_Bin_a_replaced_file_is_overwritten()
        {
            if (!IsProject)
                Assert.Ignore("Only projects use the Recycle Bin");
            _fileSystem.Setup(x => x.MoveToRecycleBin(It.IsAny<string>())).Throws(new IOException("no bin"));

            Record(() => _packFileService.AddFilesToPack(_container, [File("units", "sword.dds", "newer")]));
            Assert.That(Contents(), Does.Contain("units\\sword.dds=newer"));
            Assert.That(_history.CanUndo, Is.False);

            _packFileService.AddFilesToPack(_container, [File("", "sword.dds", "moved")]);
            Record(() => _packFileService.MoveFile(_container, Find("sword.dds"), "units", replaceFile: true));
            Assert.That(Contents(), Does.Contain("units\\sword.dds=moved"));

            _history.Undo();
            Assert.That(Contents(), Does.Contain("sword.dds=moved"));
            Assert.That(_container.ContainsFile("units\\sword.dds"), Is.False);
        }

        [Test]
        public void Only_the_last_hundred_steps_are_kept()
        {
            for (var i = 0; i < 101; i++)
                Record(() => _packFileService.CreateFolder(_container, $"folder{i}"));

            var steps = 0;
            for (; _history.CanUndo; steps++)
                _history.Undo();
            Assert.That(steps, Is.EqualTo(100));
        }
    }
}
