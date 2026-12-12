using AssetEditor.Hosting.Plugins;
using AssetEditor.ViewModels;
using Moq;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;
using FakeWeb = E2EVerification.PluginListServiceTests.FakeWeb;

namespace E2EVerification
{
    // Settings > Plugins > Browse, and the changes waiting for a restart below it
    public class PluginBrowserViewModelTests
    {
        string _root = null!;
        FakeWeb _web = null!;
        PluginInstaller _installer = null!;
        Mock<IStandardDialogs> _dialogs = null!;
        ApplicationSettingsService _settings = null!;
        PluginListViewModel _installed = null!;
        PluginChangesViewModel _changes = null!;
        PluginBrowserViewModel _browser = null!;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "AePluginBrowser_" + Guid.NewGuid().ToString("N"));
            _web = new FakeWeb();
            _installer = new PluginInstaller(Path.Combine(_root, "Plugins"), Path.Combine(_root, "PluginChanges"));
            _dialogs = new Mock<IStandardDialogs>();
            _dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.Cancel);
            _settings = new ApplicationSettingsService();
        }

        [TearDown]
        public void TearDown()
        {
            _web.Dispose();
            if (Directory.Exists(_root))
                Directory.Delete(_root, true);
        }

        void Create(params PluginRecord[] plugins)
        {
            var localization = new LocalizationManager();
            localization.LoadLanguage("en");
            var catalog = new PluginCatalog(plugins);
            var service = new PluginListService(_installer, new HttpClient(_web), Path.Combine(_root, "plugins.json"));
            _changes = new PluginChangesViewModel(_installer, catalog, _settings, _dialogs.Object, localization);
            _installed = new PluginListViewModel(catalog, _settings.CurrentSettings, localization, _changes);
            _browser = new PluginBrowserViewModel(service, _installer, _changes, _dialogs.Object, localization, new Version(0, 80, 0));
        }

        PluginRecord Installed(string id, string version = "1.0.0", params string[] dependsOn) =>
            new(id, id + " name", version, "0.80.0", PluginSource.Folder, Path.Combine(_root, "Plugins", id), PluginStatus.Loaded) { DependsOn = dependsOn };

        static readonly PluginRecord s_builtIn = new("kitbash", "Kitbash", "0.80.0", null, PluginSource.BuiltIn, @"C:\AssetEditor\Plugins\kitbash", PluginStatus.Loaded);

        async Task Open()
        {
            _browser.IsOpen = true;
            await (_browser.RefreshCommand.ExecutionTask ?? Task.CompletedTask);
        }

        PluginBrowserItem Item(string id) => _browser.Plugins.Single(x => x.Plugin.Id == id);

        string[] Changes() => _changes.Items.Select(x => x.Text).ToArray();

        [Test]
        public async Task The_list_is_downloaded_when_the_tab_is_first_opened()
        {
            _web.SetList(FakeWeb.Plugin("b", _web.AddRelease("b")), FakeWeb.Plugin("a", _web.AddRelease("a")));
            Create();
            Assert.That(_browser.Plugins, Is.Empty);

            await Open();
            Assert.That(_browser.Plugins.Select(x => x.Name), Is.EqualTo(new[] { "a name", "b name" }));
            Assert.That(_browser.Message, Is.Null);
            Assert.That(_browser.SelectedPlugin, Is.EqualTo(_browser.Plugins[0]));

            // Only Refresh downloads it again
            _web.SetList();
            _browser.IsOpen = false;
            await Open();
            Assert.That(_browser.Plugins, Has.Count.EqualTo(2));
            await _browser.RefreshCommand.ExecuteAsync(null);
            Assert.That(_browser.Plugins, Is.Empty);
            Assert.That(_browser.Message, Is.EqualTo("No plugins are listed yet."));
        }

        [Test]
        public async Task Search_matches_every_word_and_keeps_the_selection()
        {
            _web.SetList(FakeWeb.Plugin("apple", _web.AddRelease("apple")), FakeWeb.Plugin("banana", _web.AddRelease("banana")));
            Create();
            await Open();
            _browser.SelectedPlugin = Item("banana");

            _browser.SearchText = "NAME ban";
            Assert.That(_browser.Plugins.Single().Plugin.Id, Is.EqualTo("banana"));
            _browser.SearchText = "";
            Assert.That(_browser.SelectedPlugin, Is.EqualTo(Item("banana")));
            _browser.SearchText = "banana cherry";
            Assert.That(_browser.Plugins, Is.Empty);
            Assert.That(_browser.SelectedPlugin, Is.Null);
        }

        [Test]
        public async Task Each_plugin_shows_its_status()
        {
            _web.SetList(
                FakeWeb.Plugin("new", _web.AddRelease("new")),
                FakeWeb.Plugin("same", _web.AddRelease("same", "1.0")),
                FakeWeb.Plugin("older", _web.AddRelease("older", "1.1.0")),
                FakeWeb.Plugin("dev", _web.AddRelease("dev", "1.1.0")),
                FakeWeb.Plugin("future", _web.AddRelease("future", builtFor: "0.99.0")),
                FakeWeb.Plugin("past", _web.AddRelease("past", builtFor: "0.79.0")));
            Create(Installed("same"), Installed("older"), Installed("dev") with { Folder = @"C:\dev\DevPlugins\dev" });
            await Open();

            string Describe(string id) => $"{Item(id).Status}, {(Item(id).CanInstall ? Item(id).InstallText : "-")}, {(Item(id).CanRemove ? "Remove" : "-")}";
            Assert.That(Describe("new"), Is.EqualTo("Not installed, Install, -"));
            Assert.That(Describe("same"), Is.EqualTo("Installed, -, Remove"));
            Assert.That(Describe("older"), Is.EqualTo("Update available, Update, Remove"));
            Assert.That(Describe("dev"), Is.EqualTo("Installed, -, -"));
            Assert.That(Describe("future"), Is.EqualTo("Not available, -, -"));
            Assert.That(Describe("past"), Is.EqualTo("Not installed, Install, -"));

            Assert.That(Item("new").Note, Is.Null);
            Assert.That(Item("dev").Note, Does.Contain(@"C:\dev\DevPlugins\dev"));
            Assert.That(Item("future").Note, Is.EqualTo("It needs AssetEditor 0.99.0. This is 0.80.0."));
            Assert.That(Item("past").Note, Does.Contain("built for AssetEditor 0.79.0"));
        }

        [Test]
        public async Task Installing_waits_for_a_restart_and_can_be_cancelled()
        {
            _web.SetList(FakeWeb.Plugin("top", _web.AddRelease("top", "1.2.0", dependsOn: ["bottom", "kitbash"])), FakeWeb.Plugin("bottom", _web.AddRelease("bottom", "2.0.0")));
            Create(s_builtIn, Installed("bottom") with { Id = "unrelated" });
            await Open();
            Assert.That(Item("top").DependsOn, Is.EqualTo("bottom name, Kitbash"));

            await _browser.InstallCommand.ExecuteAsync(Item("top"));
            Assert.That(_browser.Message, Is.Null);
            Assert.That(Changes(), Is.EqualTo(new[] { "Install bottom name 2.0.0", "Install top name 1.2.0" }));
            Assert.That(Item("top").Status, Is.EqualTo("Needs a restart"));
            Assert.That(Item("top").CanInstall, Is.False);

            _changes.CancelCommand.Execute(_changes.Items[1]);
            Assert.That(Changes(), Is.EqualTo(new[] { "Install bottom name 2.0.0" }));
            Assert.That(Item("top").Status, Is.EqualTo("Not installed"));
            Assert.That(_changes.HasItems, Is.True);
        }

        [Test]
        public async Task A_failed_install_says_why()
        {
            _web.SetList(FakeWeb.Plugin("hello", _web.AddRelease("hello")));
            Create();
            await Open();
            _web.IsOffline = true;
            await _browser.InstallCommand.ExecuteAsync(Item("hello"));
            Assert.That(_browser.Message, Does.StartWith("hello name couldn't be installed. ").And.EndsWith("Offline"));
            Assert.That(_browser.IsBusy, Is.False);
            Assert.That(_changes.HasItems, Is.False);

            await _browser.RefreshCommand.ExecuteAsync(null);
            Assert.That(_browser.Message, Does.StartWith("The list couldn't be downloaded, so this is the one from "));
            Assert.That(_browser.Plugins, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task Installing_a_plugin_again_turns_it_back_on_but_an_update_doesnt()
        {
            _settings.CurrentSettings.DisabledPlugins = ["gone", "here", "other"];
            _web.SetList(FakeWeb.Plugin("gone", _web.AddRelease("gone")), FakeWeb.Plugin("here", _web.AddRelease("here", "2.0.0")));
            Create(Installed("here"));
            await Open();
            await _browser.InstallCommand.ExecuteAsync(Item("gone"));
            await _browser.InstallCommand.ExecuteAsync(Item("here"));
            Assert.That(Changes(), Is.EqualTo(new[] { "Install gone name 1.0.0", "Update here name to 2.0.0" }));
            Assert.That(_settings.CurrentSettings.DisabledPlugins, Is.EqualTo(new[] { "here", "other" }));
        }

        [Test]
        public void Removing_only_asks_if_other_plugins_need_it()
        {
            Create(s_builtIn, Installed("bottom"), Installed("top", "1.0.0", "Bottom"));
            PluginListItem Row(string id) => _installed.Plugins.Single(x => x.Id == id);

            _installed.SelectedPlugin = Row("kitbash");
            Assert.That(_installed.CanRemoveSelected, Is.False);

            _installed.SelectedPlugin = Row("bottom");
            Assert.That(_installed.CanRemoveSelected, Is.True);
            _installed.RemoveSelectedCommand.Execute(null);
            _dialogs.Verify(x => x.ShowYesNoBox(It.Is<string>(m => m.Contains("top name")), "Remove bottom name"), Times.Once);
            Assert.That(Changes(), Is.Empty);

            _installed.SelectedPlugin = Row("top");
            _installed.RemoveSelectedCommand.Execute(null);
            Assert.That(_installed.CanRemoveSelected, Is.False);

            // Nothing that stays needs it now
            _installed.SelectedPlugin = Row("bottom");
            _installed.RemoveSelectedCommand.Execute(null);
            Assert.That(Changes(), Is.EqualTo(new[] { "Remove bottom name", "Remove top name" }));
            _dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        async Task InstallFromFile(byte[] content)
        {
            Directory.CreateDirectory(_root);
            var path = Path.Combine(_root, "file.zip");
            File.WriteAllBytes(path, content);
            _dialogs.Setup(x => x.ShowSystemOpenFileDialog(false, "Plugin zip|*.zip")).Returns(new SystemOpenFileDialogResult(true, [path]));
            await _browser.InstallFromFileCommand.ExecuteAsync(null);
        }

        [Test]
        public async Task Installs_from_a_file()
        {
            Create(s_builtIn);
            await InstallFromFile(PluginInstallerTests.PluginZip("hello").ToArray());
            Assert.That(_browser.Message, Is.Null);
            Assert.That(Changes(), Is.EqualTo(new[] { "Install hello name 1.0.0" }));

            await InstallFromFile(PluginInstallerTests.PluginZip("Kitbash").ToArray());
            Assert.That(_browser.Message, Does.Contain("same id as AssetEditor's own Kitbash plugin"));
            await InstallFromFile("not a zip"u8.ToArray());
            Assert.That(_browser.Message, Does.StartWith("file.zip couldn't be installed. "));
            Assert.That(Changes(), Is.EqualTo(new[] { "Install hello name 1.0.0" }));

            var needy = new PluginManifest("needy", "Needy", "1.0.0", "0.80.0", "Plugin.dll", ["kitbash", "hello", "missing"]).ToJson();
            await InstallFromFile(PluginInstallerTests.Zip(("plugin.json", needy), ("Plugin.dll", "")).ToArray());
            Assert.That(_browser.Message, Is.EqualTo("Needy also needs these plugins, so install them too: missing"));
            Assert.That(Changes(), Has.Length.EqualTo(2));
        }

        [Test]
        public async Task A_withdrawn_plugin_isnt_offered_or_installed_from_a_file()
        {
            _web.SetList(
                new { id = "hello", name = "Hello", repo = "https://example.com/hello", releases = new[] { _web.AddRelease("hello") }, revoked = "Sends your tokens somewhere" },
                FakeWeb.Plugin("other", _web.AddRelease("other")));
            Create();
            await Open();
            Assert.That(_browser.Plugins.Select(x => x.Plugin.Id), Is.EqualTo(new[] { "other" }));

            await InstallFromFile(PluginInstallerTests.PluginZip("hello").ToArray());
            Assert.That(_browser.Message, Does.Contain("withdrawn from the plugin list: Sends your tokens somewhere"));
            Assert.That(Changes(), Is.Empty);
        }

        [Test]
        public void What_the_last_start_couldnt_do_is_shown()
        {
            _installer.Stage(_installer.Unpack(PluginInstallerTests.PluginZip("hello")));
            Directory.Delete(Path.Combine(_root, "PluginChanges", "Unpacked"), true);
            _installer.ApplyPending();
            Create(Installed("hello"));
            Assert.That(_changes.Failures, Does.StartWith("The change to hello name couldn't be made. "));
        }
    }
}
