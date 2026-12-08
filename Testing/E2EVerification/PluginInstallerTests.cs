using System.IO.Compression;
using AssetEditor.Services.Plugins;
using Shared.Core.Plugins;

namespace E2EVerification
{
    public class PluginInstallerTests
    {
        string _root = null!;
        string _plugins = null!;
        string _changes = null!;
        PluginInstaller _installer = null!;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "AePluginInstaller_" + Guid.NewGuid().ToString("N"));
            _plugins = Path.Combine(_root, "Plugins");
            _changes = Path.Combine(_root, "PluginChanges");
            _installer = new PluginInstaller(_plugins, _changes);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root) == false)
                return;
            foreach (var file in Directory.GetFiles(_root, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(_root, true);
        }

        internal static string Manifest(string id, string version = "1.0.0", string entryAssembly = "Plugin.dll") =>
            new PluginManifest(id, id + " name", version, "0.79.0", entryAssembly).ToJson();

        internal static MemoryStream Zip(params (string Name, string Content)[] files)
        {
            var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (name, content) in files)
                {
                    using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                    writer.Write(content);
                }
            }
            stream.Position = 0;
            return stream;
        }

        internal static MemoryStream PluginZip(string id, string version = "1.0.0", string folder = "") =>
            Zip((folder + "plugin.json", Manifest(id, version)), (folder + "Plugin.dll", version), (folder + "docs/help.html", "help"));

        void Stage(string id, string version = "1.0.0") => _installer.Stage(_installer.Unpack(PluginZip(id, version)));

        string AddInstalled(string folderName, string id, string version = "1.0.0")
        {
            var folder = Path.Combine(_plugins, folderName);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "plugin.json"), Manifest(id, version));
            File.WriteAllText(Path.Combine(folder, "Plugin.dll"), version);
            return folder;
        }

        // What the next start does, and the plugins it then finds
        string[] Restart()
        {
            _installer = new PluginInstaller(_plugins, _changes);
            _installer.ApplyPending();
            return Installed();
        }

        string[] Installed() => PluginDiscovery.Find([_plugins]).Select(x => $"{Path.GetFileName(x.Folder)}: {x.Id} {x.Manifest?.Version}").ToArray();

        string[] Pending() => _installer.GetPending().Select(x => $"{x.Id} {x.Install?.Version ?? "removed"}").ToArray();

        string[] Leftovers() => Directory.Exists(_changes) ? Directory.GetFiles(_changes, "*", SearchOption.AllDirectories) : [];

        [Test]
        public void A_plugin_is_installed_at_the_next_start()
        {
            Stage("hello");
            Assert.That(Installed(), Is.Empty);
            Assert.That(Pending(), Is.EqualTo(new[] { "hello 1.0.0" }));

            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 1.0.0" }));
            Assert.That(Path.Combine(_plugins, "hello", "docs", "help.html"), Does.Exist);
            Assert.That(Pending(), Is.Empty);
            Assert.That(_installer.Failures, Is.Empty);
            Assert.That(Leftovers(), Is.Empty);

            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 1.0.0" }));
        }

        [Test]
        public void A_zip_of_the_plugins_folder_works_too()
        {
            _installer.Stage(_installer.Unpack(PluginZip("hello", folder: "My folder/")));
            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 1.0.0" }));
            Assert.That(Path.Combine(_plugins, "hello", "Plugin.dll"), Does.Exist);
        }

        [Test]
        public void An_update_replaces_every_copy_whatever_its_folder_is_called()
        {
            var first = AddInstalled("Hello Editor", "Hello");
            File.WriteAllText(Path.Combine(first, "left over.txt"), "");
            AddInstalled("hello-0.9", "hello", "0.9.0");
            AddInstalled("other", "other");
            Stage("hello", "2.0.0");

            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 2.0.0", "other: other 1.0.0" }));
            Assert.That(Path.Combine(_plugins, "hello", "left over.txt"), Does.Not.Exist);
            Assert.That(Leftovers(), Is.Empty);
        }

        [Test]
        public void A_folder_with_the_id_as_its_name_but_another_plugin_in_it_stays()
        {
            AddInstalled("hello", "other");
            Stage("hello");
            Assert.That(Restart(), Is.EqualTo(new[] { "hello: other 1.0.0", "hello-2: hello 1.0.0" }));
        }

        [Test]
        public void A_plugin_is_removed_at_the_next_start()
        {
            AddInstalled("Hello Editor", "hello");
            AddInstalled("other", "other");
            _installer.StageRemoval("hello");
            Assert.That(Installed(), Has.Length.EqualTo(2));
            Assert.That(Pending(), Is.EqualTo(new[] { "hello removed" }));

            Assert.That(Restart(), Is.EqualTo(new[] { "other: other 1.0.0" }));
            Assert.That(Pending(), Is.Empty);
            Assert.That(Leftovers(), Is.Empty);
        }

        [Test]
        public void The_last_change_to_a_plugin_wins()
        {
            AddInstalled("hello", "hello");
            Stage("hello", "2.0.0");
            Stage("hello", "3.0.0");
            Assert.That(Pending(), Is.EqualTo(new[] { "hello 3.0.0" }));

            _installer.StageRemoval("hello");
            Assert.That(Pending(), Is.EqualTo(new[] { "hello removed" }));

            Stage("hello", "4.0.0");
            Assert.That(Pending(), Is.EqualTo(new[] { "hello 4.0.0" }));
            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 4.0.0" }));
        }

        [Test]
        public void A_cancelled_change_isnt_made()
        {
            AddInstalled("hello", "hello");
            Stage("hello", "2.0.0");
            _installer.Cancel("hello");
            Assert.That(Leftovers(), Is.Empty);

            _installer.StageRemoval("hello");
            _installer.Cancel("hello");
            Assert.That(Pending(), Is.Empty);
            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 1.0.0" }));
        }

        [Test]
        public void While_the_dll_is_open_the_old_version_stays_and_a_later_start_updates_it()
        {
            AddInstalled("a copy", "hello", "0.9.0");
            var folder = AddInstalled("hello", "hello");
            Stage("hello", "2.0.0");
            Stage("other");

            // As another AssetEditor that's still running does
            using (File.Open(Path.Combine(folder, "Plugin.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.That(Restart(), Is.EqualTo(new[] { "a copy: hello 0.9.0", "hello: hello 1.0.0", "other: other 1.0.0" }));
            var failure = _installer.Failures.Single();
            Assert.That(failure.Id, Is.EqualTo("hello"));
            Assert.That(failure.WillRetry, Is.True);
            Assert.That(Pending(), Is.EqualTo(new[] { "hello 2.0.0" }));

            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 2.0.0", "other: other 1.0.0" }));
            Assert.That(_installer.Failures, Is.Empty);
        }

        [Test]
        public void An_old_version_that_cant_be_deleted_doesnt_come_back()
        {
            // Another AssetEditor that has the plugin loaded lets its folder move, but not the DLL be deleted. A read-only
            // file does the same.
            var folder = AddInstalled("hello", "hello");
            File.SetAttributes(Path.Combine(folder, "Plugin.dll"), FileAttributes.ReadOnly);

            Stage("hello", "2.0.0");
            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 2.0.0" }));
            Assert.That(_installer.Failures, Is.Empty);
            Assert.That(Leftovers(), Is.Not.Empty);

            Stage("hello", "3.0.0");
            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 3.0.0" }));
            _installer.StageRemoval("hello");
            Assert.That(Restart(), Is.Empty);
            Assert.That(Directory.GetDirectories(_plugins), Is.Empty);

            foreach (var file in Leftovers())
                File.SetAttributes(file, FileAttributes.Normal);
            Restart();
            Assert.That(Leftovers(), Is.Empty);
        }

        [Test]
        public void If_it_stopped_before_the_new_version_was_in_place_it_starts_over()
        {
            var folder = AddInstalled("hello", "hello");
            Stage("hello", "2.0.0");
            MoveToOld(folder, "hello");

            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 2.0.0" }));
            Assert.That(_installer.Failures, Is.Empty);
            Assert.That(Leftovers(), Is.Empty);
        }

        [Test]
        public void If_it_stopped_after_the_new_version_was_in_place_it_only_tidies_up()
        {
            var folder = AddInstalled("hello", "hello");
            Stage("hello", "2.0.0");
            MoveToOld(folder, "hello");
            Directory.Move(Directory.GetDirectories(Path.Combine(_changes, "Unpacked")).Single(), folder);

            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 2.0.0" }));
            Assert.That(_installer.Failures, Is.Empty);
            Assert.That(Pending(), Is.Empty);
            Assert.That(Leftovers(), Is.Empty);
        }

        [Test]
        public void If_the_unpacked_files_are_gone_the_old_version_goes_back()
        {
            var folder = AddInstalled("hello", "hello");
            Stage("hello", "2.0.0");
            MoveToOld(folder, "hello");
            Directory.Delete(Path.Combine(_changes, "Unpacked"), true);

            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 1.0.0" }));
            Assert.That(_installer.Failures.Single().WillRetry, Is.False);

            Assert.That(Restart(), Is.EqualTo(new[] { "hello: hello 1.0.0" }));
            Assert.That(_installer.Failures, Is.Empty);
        }

        [Test]
        public void If_it_stopped_during_a_removal_it_finishes_it()
        {
            var folder = AddInstalled("hello", "hello");
            _installer.StageRemoval("hello");
            MoveToOld(folder, "hello");

            Assert.That(Restart(), Is.Empty);
            Assert.That(_installer.Failures, Is.Empty);
            Assert.That(Leftovers(), Is.Empty);
        }

        void MoveToOld(string folder, string id)
        {
            var old = Path.Combine(_changes, "Old", id);
            Directory.CreateDirectory(old);
            Directory.Move(folder, Path.Combine(old, Path.GetFileName(folder)));
        }

        [Test]
        public void Unpacked_plugins_that_were_never_staged_are_deleted_after_a_day()
        {
            var recent = _installer.Unpack(PluginZip("recent"));
            var old = _installer.Unpack(PluginZip("old"));
            Directory.SetCreationTimeUtc(old.Folder, DateTime.UtcNow.AddDays(-2));

            Restart();
            Assert.That(recent.Folder, Does.Exist);
            Assert.That(old.Folder, Does.Not.Exist);
        }

        static IEnumerable<TestCaseData> BadZips()
        {
            yield return new TestCaseData(new MemoryStream("not a zip"u8.ToArray()), "couldn't be unpacked").SetArgDisplayNames("not a zip");
            yield return new TestCaseData(Zip(("readme.txt", "")), "has no plugin.json").SetArgDisplayNames("no manifest");
            yield return new TestCaseData(Zip(("plugin.json", "{")), "couldn't be read").SetArgDisplayNames("broken manifest");
            yield return new TestCaseData(Zip(("plugin.json", Manifest("hello"))), "doesn't have the DLL").SetArgDisplayNames("no DLL");
            yield return new TestCaseData(Zip(("plugin.json", Manifest("hello", entryAssembly: "x/Plugin.dll")), ("x/Plugin.dll", "")), "doesn't have the DLL").SetArgDisplayNames("DLL in a folder");
            yield return new TestCaseData(Zip(("plugin.json", Manifest("../hello")), ("Plugin.dll", "")), "isn't valid").SetArgDisplayNames("path as id");
            yield return new TestCaseData(Zip(("plugin.json", Manifest("hello")), ("Plugin.dll", ""), ("../../evil.txt", "")), "couldn't be unpacked").SetArgDisplayNames("file outside the folder");
        }

        [TestCaseSource(nameof(BadZips))]
        public void A_bad_zip_is_refused_and_leaves_nothing_behind(MemoryStream zip, string expected)
        {
            Assert.That(() => _installer.Unpack(zip), Throws.TypeOf<PluginInstallException>().With.Message.Contains(expected));
            Assert.That(Leftovers(), Is.Empty);
            Assert.That(Directory.GetFiles(_root, "*", SearchOption.AllDirectories), Is.Empty);
        }

        [Test]
        public void Only_folders_directly_in_the_plugins_folder_are_managed()
        {
            Assert.That(_installer.Manages(Path.Combine(_plugins, "hello")), Is.True);
            Assert.That(_installer.Manages(Path.Combine(_plugins.ToUpperInvariant(), "hello") + "\\"), Is.True);
            Assert.That(_installer.Manages(Path.Combine(_root, "DevPlugins", "hello")), Is.False);
            Assert.That(_installer.Manages(null), Is.False);
        }
    }
}
