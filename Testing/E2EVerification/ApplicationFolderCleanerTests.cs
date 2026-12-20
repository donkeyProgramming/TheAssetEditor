using AssetEditor.Services;
using Shared.Core.PackFiles.Utility;

namespace E2EVerification
{
    public class ApplicationFolderCleanerTests
    {
        string _root = null!;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "AeFolderCleanerTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        [Test]
        public void Clear_deletes_everything_but_the_plugins_folder_and_empties_the_cache()
        {
            File.WriteAllText(Path.Combine(_root, "ApplicationSettings.json"), "{}");
            Directory.CreateDirectory(Path.Combine(_root, "Logs"));
            File.WriteAllText(Path.Combine(_root, "Logs", "log.txt"), "x");
            Directory.CreateDirectory(Path.Combine(_root, "Cache", "Audio"));
            var plugin = Path.Combine(_root, "Plugins", "Hello", "plugin.json");
            Directory.CreateDirectory(Path.GetDirectoryName(plugin)!);
            File.WriteAllText(plugin, "{}");

            var notDeleted = ApplicationFolderCleaner.Clear(_root);

            Assert.That(notDeleted, Is.Empty);
            Assert.That(File.Exists(plugin), Is.True);
            Assert.That(Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName), Is.EquivalentTo(new[] { "Plugins", "Cache" }));
            Assert.That(Directory.EnumerateFileSystemEntries(Path.Combine(_root, "Cache")), Is.Empty);
        }

        [Test]
        public void The_folder_kept_for_a_closed_pack_goes_with_its_record_first()
        {
            var temp = Path.Combine(_root, "Temp");
            var packs = Path.Combine(temp, "Packs");
            var kept = PackEditingFolder.Create(packs, "mymod", "mymod");
            kept.WriteRecord(Path.Combine(_root, "mymod.pack"), null);
            kept.Dispose();
            var keptFolder = Path.GetDirectoryName(kept.ProjectFolderPath)!;
            using var inUse = PackEditingFolder.Create(packs, "open", "open");
            inUse.WriteRecord(Path.Combine(_root, "open.pack"), null);

            PackEditingFolder.DeleteUnusedRecords(packs);

            Assert.That(File.Exists(Path.Combine(keptFolder, "pack_editing.json")), Is.False);
            Assert.That(File.Exists(Path.Combine(Path.GetDirectoryName(inUse.ProjectFolderPath)!, "pack_editing.json")), Is.True);

            var notDeleted = ApplicationFolderCleaner.ClearFolder(temp);

            Assert.That(notDeleted, Is.Empty);
            Assert.That(Directory.Exists(keptFolder), Is.False);
        }

        // A pack being edited has its files in Temp until it is closed
        [Test]
        public void The_folder_of_a_pack_being_edited_is_left_and_the_rest_of_temp_still_goes()
        {
            var temp = Path.Combine(_root, "Temp");
            using var packBeingEdited = PackEditingFolder.Create(Path.Combine(temp, "Packs"), "mymod", "mymod");
            File.WriteAllText(Path.Combine(packBeingEdited.ProjectFolderPath, "unsaved.txt"), "x");
            var leftOver = Path.Combine(temp, "Packs", "leftover", "crashed");
            Directory.CreateDirectory(leftOver);
            File.WriteAllText(Path.Combine(leftOver, "file.txt"), "x");
            File.WriteAllText(Path.Combine(temp, "other.txt"), "x");

            var notDeleted = ApplicationFolderCleaner.ClearFolder(temp);

            Assert.That(notDeleted, Is.Empty);
            Assert.That(File.Exists(Path.Combine(packBeingEdited.ProjectFolderPath, "unsaved.txt")), Is.True);
            Assert.That(Directory.EnumerateFileSystemEntries(temp).Select(Path.GetFileName), Is.EqualTo(new[] { "Packs" }));
            Assert.That(Directory.EnumerateFileSystemEntries(Path.Combine(temp, "Packs")), Is.EqualTo(new[] { Path.GetDirectoryName(packBeingEdited.ProjectFolderPath) }));
        }

        // The saved plugin list says which plugins were withdrawn, so startup doesn't load them
        [Test]
        public void Clear_keeps_the_saved_plugin_list()
        {
            var cache = Path.Combine(_root, "Cache");
            Directory.CreateDirectory(Path.Combine(cache, "Audio"));
            File.WriteAllText(Path.Combine(cache, "CachedGameFiles.db"), "x");
            File.WriteAllText(Path.Combine(cache, "plugins.json"), "[]");

            var notDeleted = ApplicationFolderCleaner.Clear(_root);

            Assert.That(notDeleted, Is.Empty);
            Assert.That(Directory.EnumerateFileSystemEntries(cache).Select(Path.GetFileName), Is.EqualTo(new[] { "plugins.json" }));
        }

        [Test]
        public void A_locked_file_is_left_and_the_rest_still_goes()
        {
            var locked = Path.Combine(_root, "Logs", "current.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(locked)!);
            Directory.CreateDirectory(Path.Combine(_root, "Schemas"));
            File.WriteAllText(Path.Combine(_root, "ApplicationSettings.json"), "{}");

            IReadOnlyList<string> notDeleted;
            using (new FileStream(locked, FileMode.Create, FileAccess.Write, FileShare.Read))
                notDeleted = ApplicationFolderCleaner.Clear(_root);

            Assert.That(notDeleted, Is.EqualTo(new[] { Path.Combine(_root, "Logs") }));
            Assert.That(Directory.Exists(Path.Combine(_root, "Schemas")), Is.False);
            Assert.That(File.Exists(Path.Combine(_root, "ApplicationSettings.json")), Is.False);
        }

        // The update prompt comes up while the audio cache is being built
        [Test]
        public void ClearCache_leaves_a_cache_in_use_and_the_plugin_list()
        {
            var inUse = Path.Combine(_root, "CachedAudioData.db");
            File.WriteAllText(Path.Combine(_root, "CachedGameFiles.db"), "x");
            File.WriteAllText(Path.Combine(_root, "plugins.json"), "[]");

            IReadOnlyList<string> notDeleted;
            using (new FileStream(inUse, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite))
                notDeleted = ApplicationFolderCleaner.ClearCache(_root);

            Assert.That(notDeleted, Is.EqualTo(new[] { inUse }));
            Assert.That(Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName), Is.EquivalentTo(new[] { "CachedAudioData.db", "plugins.json" }));
        }

        [Test]
        public void A_missing_folder_is_nothing_to_do()
        {
            Assert.That(ApplicationFolderCleaner.Clear(Path.Combine(_root, "missing")), Is.Empty);
            Assert.That(ApplicationFolderCleaner.ClearCache(Path.Combine(_root, "missing")), Is.Empty);
            Assert.That(ApplicationFolderCleaner.ClearFolder(Path.Combine(_root, "missing")), Is.Empty);
            Assert.That(ApplicationFolderCleaner.FolderSize(Path.Combine(_root, "missing")), Is.Zero);
        }

        [Test]
        public void ClearFolder_empties_the_folder_but_keeps_it()
        {
            Directory.CreateDirectory(Path.Combine(_root, "Audio"));
            File.WriteAllText(Path.Combine(_root, "Audio", "a.wav"), "x");
            File.WriteAllText(Path.Combine(_root, "b.tmp"), "x");

            Assert.That(ApplicationFolderCleaner.ClearFolder(_root), Is.Empty);
            Assert.That(Directory.Exists(_root), Is.True);
            Assert.That(Directory.EnumerateFileSystemEntries(_root), Is.Empty);
        }

        [Test]
        public void FolderSize_counts_the_files_in_subfolders_too()
        {
            Directory.CreateDirectory(Path.Combine(_root, "Sub"));
            File.WriteAllBytes(Path.Combine(_root, "a.bin"), new byte[3]);
            File.WriteAllBytes(Path.Combine(_root, "Sub", "b.bin"), new byte[5]);

            Assert.That(ApplicationFolderCleaner.FolderSize(_root), Is.EqualTo(8));
        }

        [TestCase(0L, "0 B")]
        [TestCase(1023L, "1023 B")]
        [TestCase(2048L, "2 KB")]
        [TestCase(750L * 1024 * 1024, "750.0 MB")]
        [TestCase(2_297_000_000L, "2.1 GB")]
        public void Sizes_are_shown_in_the_largest_whole_unit(long bytes, string expected)
        {
            Assert.That(AssetEditor.ViewModels.StorageFolderViewModel.FormatSize(bytes), Is.EqualTo(expected));
        }
    }
}
