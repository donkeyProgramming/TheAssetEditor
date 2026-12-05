using AssetEditor.Services.Plugins;
using Shared.Core.Plugins;

namespace E2EVerification
{
    public class PluginDiscoveryTests
    {
        string _root = null!;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "AePluginDiscovery_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_root, true);

        string PluginFolder(string parent, string name, string? json = null)
        {
            var folder = Path.Combine(_root, parent, name);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, PluginManifest.FileName),
                json ?? new PluginManifest(name.ToLowerInvariant(), name, "1.0.0", "0.79.0", name + ".dll").ToJson());
            return folder;
        }

        [Test]
        public void Finds_plugin_folders_in_a_folder_of_plugins_by_name_and_a_plugin_folder_given_directly()
        {
            PluginFolder("installed", "Zeta");
            PluginFolder("installed", "Alpha");
            Directory.CreateDirectory(Path.Combine(_root, "installed", "NotAPlugin"));
            var dev = PluginFolder("dev", "DevBuild");

            var found = PluginDiscovery.Find([dev, Path.Combine(_root, "installed"), Path.Combine(_root, "missing")]);

            Assert.That(found.Select(x => x.Id), Is.EqualTo(new[] { "devbuild", "alpha", "zeta" }));
            Assert.That(found.Select(x => x.Error), Has.All.Null);
        }

        [Test]
        public void Built_in_plugins_are_the_listed_ones_in_list_order_and_missing_ones_are_named()
        {
            var plugins = Path.Combine(_root, "Plugins");
            PluginFolder("Plugins", "Alpha");
            PluginFolder("Plugins", "Beta");
            PluginFolder("Plugins", "LeftByAnotherBranch");
            PluginFolder("Plugins", "Broken", "{ \"id\": \"broken\" }");

            var (found, missing) = PluginDiscovery.FindBuiltIn(plugins, ["Beta", "Gone", "Alpha"]);

            // The unreadable one is kept, so it shows as failed; the unlisted one is left out
            Assert.That(found.Select(x => x.Id), Is.EqualTo(new[] { "beta", "alpha", "Broken" }));
            Assert.That(missing, Is.EqualTo(new[] { "Gone" }));
        }

        [Test]
        public void A_missing_built_in_plugins_folder_finds_nothing_and_misses_everything()
        {
            var (found, missing) = PluginDiscovery.FindBuiltIn(Path.Combine(_root, "NoSuchFolder"), ["Alpha"]);

            Assert.That(found, Is.Empty);
            Assert.That(missing, Is.EqualTo(new[] { "Alpha" }));
        }

        [Test]
        public void A_folder_found_twice_is_listed_once()
        {
            var folder = PluginFolder("installed", "Alpha");

            var found = PluginDiscovery.Find([folder, Path.Combine(_root, "installed")]);

            Assert.That(found, Has.Count.EqualTo(1));
        }

        [Test]
        public void A_broken_manifest_is_found_with_its_error_and_named_after_its_folder()
        {
            PluginFolder("installed", "Broken", "{ \"id\": \"broken\" }");

            var found = PluginDiscovery.Find([Path.Combine(_root, "installed")]).Single();

            Assert.That(found.Manifest, Is.Null);
            Assert.That(found.Id, Is.EqualTo("Broken"));
            Assert.That(found.Error, Does.Contain("name"));
        }

        [Test]
        public void Reads_the_disabled_plugins_from_the_settings_file()
        {
            var file = Path.Combine(_root, "ApplicationSettings.json");
            File.WriteAllText(file, """{ "Theme": 0, "DisabledPlugins": [ "hello", "Other" ], "Plugins": {} }""");

            var disabled = PluginDiscovery.ReadDisabledPlugins(file);

            Assert.That(disabled, Is.EquivalentTo(new[] { "hello", "Other" }));
            Assert.That(disabled.Contains("OTHER"), Is.False, "ids match exactly, as Settings > Plugins matches them");
        }

        [TestCase(null)]
        [TestCase("not json at all")]
        [TestCase("""{ "Theme": 0 }""")]
        [TestCase("""{ "DisabledPlugins": "hello" }""")]
        public void A_missing_broken_or_old_settings_file_disables_nothing(string? content)
        {
            var file = Path.Combine(_root, "ApplicationSettings.json");
            if (content != null)
                File.WriteAllText(file, content);

            Assert.That(PluginDiscovery.ReadDisabledPlugins(file), Is.Empty);
        }

        // A launch profile can't expand $(ProjectDir), so dev builds are found relative to the exe, not the working directory
        [Test]
        public void Relative_plugin_paths_are_relative_to_the_exe_folder()
        {
            var exeFolder = @"C:\Repo\AssetEditor\bin\Debug\net10.0-windows\";

            var paths = PluginDiscovery.ParsePluginPaths(@"..\..\..\..\DevPlugins; D:\Other\Plugins ;""E:\Quoted"";", exeFolder);

            Assert.That(paths, Is.EqualTo(new[] { @"C:\Repo\DevPlugins", @"D:\Other\Plugins", @"E:\Quoted" }));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ; ")]
        public void No_plugin_paths_give_no_folders(string? value)
        {
            Assert.That(PluginDiscovery.ParsePluginPaths(value, @"C:\Exe"), Is.Empty);
        }

        [Test]
        public void The_default_search_paths_end_with_the_plugins_folder()
        {
            Assert.That(PluginDiscovery.DefaultSearchPaths()[^1], Is.EqualTo(Shared.Core.Misc.DirectoryHelper.PluginsDirectory));
        }
    }
}
