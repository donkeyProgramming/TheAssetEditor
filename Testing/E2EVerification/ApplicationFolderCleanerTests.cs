using AssetEditor.Services;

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
        public void Clear_deletes_everything_but_the_plugins_folder()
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
            Assert.That(Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName), Is.EqualTo(new[] { "Plugins" }));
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
        }
    }
}
