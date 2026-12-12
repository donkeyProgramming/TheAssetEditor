using AssetEditor.Hosting;
using AssetEditor.Hosting.Plugins;
using AssetEditor.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Shared.Core.Events;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // The loader registers each plugin on its own: one that throws or clashes is rolled back and startup goes on
    public class PluginLoaderTests
    {
        public interface ICoreService { }
        class CoreService : ICoreService { }
        public interface IExtensionPoint { }
        class CoreExtension : IExtensionPoint { }
        class PluginExtension : IExtensionPoint { }
        class PluginService : ICoreService { }
        class PluginOnlyService { }

        class TestPlugin(string id, Action<IServiceCollection>? configure = null, Action<IPluginRegistrar>? register = null) : AssetEditorPlugin
        {
            public override PluginInfo Info => new(id, id + " name");
            public override void ConfigureServices(IServiceCollection services) => configure?.Invoke(services);
            public override void Register(IPluginRegistrar registrar) => register?.Invoke(registrar);
        }

        class EditorA : IEditorInterface { public string DisplayName { get; set; } = ""; public void Close() { } }
        class EditorB : IEditorInterface { public string DisplayName { get; set; } = ""; public void Close() { } }

        static ServiceCollection CoreServices()
        {
            var services = new ServiceCollection();
            services.AddSingleton<ICoreService, CoreService>();
            services.AddSingleton<IExtensionPoint, CoreExtension>();
            return services;
        }

        [Test]
        public void A_folder_plugins_record_has_its_manifests_details_and_what_it_registered()
        {
            var plugin = new TestPlugin("described", register: r =>
            {
                r.AddEditor<EditorA, object>(new EditorId("Described_Editor"), "Described").AddExtension(".dsc", EditorPriority.Default).AddToToolsMenu("Misc");
                r.AddMenuItem<DescribedCommand>(MainMenu.Reports, "MenuBar.Reports.Described");
            });
            var candidate = new PluginCandidate(@"c:\plugins\described",
                new PluginManifest("described", "Described", "1.0.0", "0.79.0", "described.dll", ["builtin"], "What it does", "Someone", @"docs\help.html"));
            var services = CoreServices();
            var loader = Loader(services, new() { ["described"] = plugin });
            loader.RegisterBuiltIn(new TestPlugin("builtin"));

            loader.RegisterFolderPlugins([candidate], new HashSet<string>());

            var record = loader.Records.Single(x => x.Id == "described");
            Assert.That(record.Status, Is.EqualTo(PluginStatus.Loaded));
            Assert.That(record.Description, Is.EqualTo("What it does"));
            Assert.That(record.Author, Is.EqualTo("Someone"));
            Assert.That(record.HelpPage, Is.EqualTo(@"c:\plugins\described\docs\help.html"));
            Assert.That(record.DependsOn, Is.EqualTo(new[] { "builtin" }));
            Assert.That(record.Editors.Select(x => x.Id.Value), Is.EqualTo(new[] { "Described_Editor" }));
            Assert.That(record.MenuItems.Select(x => x.LanguageKey), Is.EqualTo(new[] { "MenuBar.Reports.Described" }));
        }

        [Test]
        public void A_help_page_is_a_web_address_or_a_path_in_the_plugins_folder()
        {
            Assert.That(PluginLoader.ResolveHelpPage("https://example.com/help", @"c:\plugins\a"), Is.EqualTo("https://example.com/help"));
            Assert.That(PluginLoader.ResolveHelpPage(@"docs\help.md", @"c:\plugins\a"), Is.EqualTo(@"c:\plugins\a\docs\help.md"));
            Assert.That(PluginLoader.ResolveHelpPage(@"..\..\docs\a.html", @"c:\app\Plugins\a", allowedRoot: @"c:\app"), Is.EqualTo(@"c:\app\docs\a.html"));
            Assert.That(PluginLoader.ResolveHelpPage(" ", @"c:\plugins\a"), Is.Null);
        }

        // Settings > Plugins opens it with the shell, and a plugin that's turned off would otherwise get to run a program
        [TestCase(@"help.exe")]
        [TestCase(@"help.html.lnk")]
        [TestCase(@"..\other\help.html")]
        [TestCase(@"c:\windows\help.html")]
        [TestCase(@"\\server\share\help.html")]
        [TestCase(@"file:///c:/windows/system32/calc.exe")]
        [TestCase(@"ms-settings:privacy")]
        [TestCase(@"search-ms:query=x")]
        public void A_help_page_that_isnt_a_document_in_the_plugins_folder_is_dropped(string helpPage)
        {
            Assert.That(PluginLoader.ResolveHelpPage(helpPage, @"c:\plugins\a"), Is.Null);
        }

        [Test]
        public void A_withdrawn_plugin_isnt_loaded_and_the_plugins_that_need_it_are_turned_off()
        {
            var loaded = new List<string>();
            var loader = Loader(CoreServices(), loaded: loaded);

            loader.RegisterFolderPlugins([Candidate("bad"), Candidate("needs-bad", "bad"), Candidate("fine")], new HashSet<string> { "bad" },
                revokedReason: x => x.Id == "bad" ? "Sends your tokens somewhere" : null);

            Assert.That(loaded, Is.EqualTo(new[] { "fine" }));
            var bad = loader.Records.Single(x => x.Id == "bad");
            Assert.That(bad.Status, Is.EqualTo(PluginStatus.Revoked), "withdrawn wins over turned off");
            Assert.That(bad.Message, Does.Contain("Sends your tokens somewhere"));
            var needsBad = loader.Records.Single(x => x.Id == "needs-bad");
            Assert.That(needsBad.Status, Is.EqualTo(PluginStatus.Disabled));
            Assert.That(needsBad.Message, Does.Contain("withdrawn"));
        }

        [Test]
        public void Started_without_plugins_none_of_them_loads_and_each_says_why()
        {
            var loaded = new List<string>();
            var loader = Loader(CoreServices(), loaded: loaded);

            loader.RegisterFolderPlugins([Candidate("a"), Candidate("b", "a")], new HashSet<string>(), notLoadedReason: "Started without plugins");

            Assert.That(loaded, Is.Empty);
            Assert.That(loader.Records.Select(x => (x.Status, x.Message)), Is.EqualTo(new[] { (PluginStatus.Disabled, "Started without plugins"), (PluginStatus.Disabled, "Started without plugins") }));
        }

        class DescribedCommand : IAeCommand { public void Execute() { } }

        static PluginCandidate Candidate(string id, params string[] dependsOn) =>
            new($@"c:\plugins\{id}", new PluginManifest(id, id + " name", "1.0.0", "0.79.0", id + ".dll", dependsOn));

        static PluginLoader Loader(IServiceCollection services, Dictionary<string, AssetEditorPlugin>? folderPlugins = null, List<string>? loaded = null) =>
            new(services, "0.79.0", candidate =>
            {
                loaded?.Add(candidate.Id);
                return folderPlugins != null && folderPlugins.TryGetValue(candidate.Id, out var plugin) ? plugin : new TestPlugin(candidate.Id);
            }, extensionPoints: [typeof(IExtensionPoint)]);

        [Test]
        public void A_plugin_that_throws_is_rolled_back_and_the_next_one_still_registers()
        {
            var services = CoreServices();
            var before = services.ToList();
            var loader = Loader(services);

            var broken = loader.RegisterBuiltIn(new TestPlugin("broken",
                configure: s =>
                {
                    s.AddSingleton<PluginOnlyService>();
                    s.RemoveAll<ICoreService>();
                },
                register: r =>
                {
                    r.AddEditor<EditorA, object>(new EditorId("Editor_A"), "A");
                    r.AddStartupTask<NoTask>();
                    throw new NotSupportedException("broken on purpose");
                }));
            var good = loader.RegisterBuiltIn(new TestPlugin("good", register: r => r.AddEditor<EditorA, object>(new EditorId("Editor_A"), "A")));

            Assert.That(broken.Status, Is.EqualTo(PluginStatus.Failed));
            Assert.That(broken.Message, Does.Contain("broken on purpose"));
            Assert.That(good.Status, Is.EqualTo(PluginStatus.Loaded));
            Assert.That(loader.Editors.Select(x => x.Id.Value), Is.EqualTo(new[] { "Editor_A" }), "the failed plugin's editor is gone, so the good one can use the id");

            // Everything the broken plugin did is undone, including the core service it removed
            var good_added = services.Except(before).ToList();
            Assert.That(services.Take(before.Count), Is.EqualTo(before));
            Assert.That(services.Any(x => x.ServiceType == typeof(PluginOnlyService) || x.ServiceType == typeof(NoTask) || x.ServiceType == typeof(StartupTaskRegistration)), Is.False);
            Assert.That(good_added.Where(x => x.ServiceType == typeof(LanguageResources)).Select(x => ((LanguageResources)x.ImplementationInstance!).Owner), Is.EqualTo(new[] { "good" }));
        }

        class NoTask : IStartupTask { public void Run() { } }

        [Test]
        public void A_second_plugin_with_the_same_id_fails()
        {
            var services = CoreServices();
            var loader = Loader(services);

            loader.RegisterBuiltIn(new TestPlugin("same", configure: s => s.AddSingleton<PluginOnlyService>()));
            var countAfterFirst = services.Count;
            var second = loader.RegisterBuiltIn(new TestPlugin("same", configure: s => s.AddSingleton<PluginOnlyService>()));

            Assert.That(second.Status, Is.EqualTo(PluginStatus.Failed));
            Assert.That(second.Message, Does.Contain("same"));
            Assert.That(services, Has.Count.EqualTo(countAfterFirst));
        }

        [Test]
        public void A_plugin_reusing_an_editor_id_fails_instead_of_stopping_startup()
        {
            var services = CoreServices();
            var loader = Loader(services);

            loader.RegisterBuiltIn(new TestPlugin("first", register: r => r.AddEditor<EditorA, object>(new EditorId("Shared_Id"), "A")));
            var countAfterFirst = services.Count;
            var second = loader.RegisterBuiltIn(new TestPlugin("second", register: r => r.AddEditor<EditorB, object>(new EditorId("Shared_Id"), "B")));

            Assert.That(second.Status, Is.EqualTo(PluginStatus.Failed));
            Assert.That(second.Message, Does.Contain("Shared_Id"));
            Assert.That(loader.Editors.Select(x => x.ViewModel), Is.EqualTo(new[] { typeof(EditorA) }));
            Assert.That(services, Has.Count.EqualTo(countAfterFirst), "EditorB's view model registration is rolled back");
        }

        class PanelA { }
        class PanelB { }

        [Test]
        public void A_plugin_reusing_a_panel_id_fails_and_the_first_keeps_it()
        {
            var services = CoreServices();
            var loader = Loader(services);

            var first = loader.RegisterBuiltIn(new TestPlugin("first", register: r => r.AddPanel<PanelA, System.Windows.Controls.UserControl>("shared-panel", "Key.A")));
            var countAfterFirst = services.Count;
            var second = loader.RegisterBuiltIn(new TestPlugin("second", register: r => r.AddPanel<PanelB, System.Windows.Controls.UserControl>("shared-panel", "Key.B")));

            Assert.That(first.Panels.Select(x => x.ViewModelType), Is.EqualTo(new[] { typeof(PanelA) }));
            Assert.That(second.Status, Is.EqualTo(PluginStatus.Failed));
            Assert.That(second.Message, Does.Contain("shared-panel"));
            Assert.That(services, Has.Count.EqualTo(countAfterFirst), "PanelB and its registration are rolled back");
        }

        [Test]
        public void A_shortcut_wpf_cant_bind_fails_the_plugin()
        {
            var services = CoreServices();
            var loader = Loader(services);

            var record = loader.RegisterBuiltIn(new TestPlugin("bad-key", register: r => r.AddMenuItem<DescribedCommand>(MainMenu.Reports, "MenuBar.Reports.Bad", shortcut: "Ctrl+Nonsense")));

            Assert.That(record.Status, Is.EqualTo(PluginStatus.Failed));
            Assert.That(record.Message, Does.Contain("Ctrl+Nonsense"));
        }

        [Test]
        public void A_shortcut_core_or_an_earlier_plugin_has_loads_with_a_warning()
        {
            var services = CoreServices();
            var loader = Loader(services);

            var first = loader.RegisterBuiltIn(new TestPlugin("first", register: r => r.AddMenuItem<DescribedCommand>(MainMenu.Reports, "MenuBar.First", shortcut: "Ctrl+Shift+H")));
            var second = loader.RegisterBuiltIn(new TestPlugin("second", register: r =>
            {
                r.AddMenuItem<DescribedCommand>(MainMenu.Reports, "MenuBar.Second", shortcut: "Ctrl+Shift+H");
                r.AddMenuItem<DescribedCommand>(MainMenu.Reports, "MenuBar.Search", shortcut: "Ctrl+Shift+F");
                r.AddMenuItem<DescribedCommand>(MainMenu.Reports, "MenuBar.Free", shortcut: "Ctrl+Shift+J");
            }));

            Assert.That(first.Warnings, Is.Empty);
            Assert.That(second.Status, Is.EqualTo(PluginStatus.Loaded), "the items still work, without the keys");
            Assert.That(second.Warnings, Has.Count.EqualTo(2));
            Assert.That(second.Warnings[0], Does.Contain("MenuBar.Second").And.Contain("MenuBar.First"));
            Assert.That(second.Warnings[1], Does.Contain("MenuBar.Search").And.Contain("AssetEditor uses itself"));
        }

        [Test]
        public void Replacing_a_core_service_loads_with_a_warning()
        {
            var services = CoreServices();
            var loader = Loader(services);

            var record = loader.RegisterBuiltIn(new TestPlugin("replacer", configure: s => s.AddSingleton<ICoreService, PluginService>()));

            Assert.That(record.Status, Is.EqualTo(PluginStatus.Loaded));
            Assert.That(record.Warnings, Has.One.Contains(typeof(ICoreService).FullName));
        }

        [Test]
        public void Replacing_a_service_of_a_plugin_inside_the_exe_loads_with_a_warning()
        {
            var loader = Loader(CoreServices());
            loader.RegisterBuiltIn(new TestPlugin("shared", configure: s => s.AddSingleton<PluginOnlyService>()));

            loader.TreatRegisteredAsCore();
            var record = loader.RegisterBuiltIn(new TestPlugin("replacer", configure: s => s.AddSingleton(new PluginOnlyService())));

            Assert.That(record.Warnings, Has.One.Contains(nameof(PluginOnlyService)));
        }

        [Test]
        public void Replacing_one_of_the_hosts_services_loads_with_a_warning()
        {
            var replacer = new TestPlugin("replacer", configure: s => s.AddSingleton(Mock.Of<IEditorManager>()));
            var config = new DependencyInjectionConfig(null, false, [replacer]);
            using var provider = (IDisposable)config.Build(false);

            Assert.That(config.Catalog.Plugins.Single().Warnings, Has.One.Contains(typeof(IEditorManager).FullName));
        }

        // Registering the class core registers, with core's lifetime, changes nothing
        [Test]
        public void Registering_a_core_service_as_core_does_gives_no_warning()
        {
            var services = CoreServices();
            var loader = Loader(services);

            var record = loader.RegisterBuiltIn(new TestPlugin("same", configure: s => s.AddSingleton<ICoreService, CoreService>()));

            Assert.That(record.Warnings, Is.Empty);
        }

        [Test]
        public void Removing_a_core_service_loads_with_a_warning()
        {
            var services = CoreServices();
            var loader = Loader(services);

            var record = loader.RegisterBuiltIn(new TestPlugin("remover", configure: s => s.RemoveAll<ICoreService>()));

            Assert.That(record.Warnings, Has.One.Contains("removes").And.Contains(typeof(ICoreService).FullName));
        }

        [Test]
        public void Adding_to_an_extension_point_or_its_own_services_gives_no_warning()
        {
            var services = CoreServices();
            var loader = Loader(services);

            var record = loader.RegisterBuiltIn(new TestPlugin("adder",
                configure: s =>
                {
                    s.AddSingleton<PluginOnlyService>();
                    s.AddSingleton<IExtensionPoint, PluginExtension>();
                },
                register: r =>
                {
                    r.AddEditor<EditorA, object>(new EditorId("Editor_A"), "A");
                    r.AddStartupTask<NoTask>();
                }));

            Assert.That(record.Status, Is.EqualTo(PluginStatus.Loaded));
            Assert.That(record.Warnings, Is.Empty);
        }

        // The built-in plugins only add to core; a warning here means one replaces a core service
        [Test]
        public void The_built_in_plugins_replace_no_core_service()
        {
            var config = new DependencyInjectionConfig(AssetEditorHost.CreateSetup(), false);
            using var provider = (IDisposable)config.Build(false);

            Assert.That(config.Catalog.Plugins, Is.Not.Empty);
            Assert.That(config.Catalog.Plugins.Where(x => x.Status != PluginStatus.Loaded), Is.Empty);
            Assert.That(config.Catalog.Plugins.SelectMany(x => x.Warnings.Select(w => $"{x.Id}: {w}")), Is.Empty);
            Assert.That(config.Catalog.Plugins.Select(x => x.Source), Has.All.EqualTo(PluginSource.BuiltIn));
            Assert.That(config.Catalog.Plugins.Select(x => x.Version), Has.All.EqualTo(AssetEditorHost.Version));
        }

        // With the app's own dialogs, which the test runner replaces: they and the pack-file layer must not need each other
        [Test]
        public void The_apps_own_registrations_resolve()
        {
            var config = new DependencyInjectionConfig(AssetEditorHost.CreateSetup(), false);

            Assert.That(() => ((IDisposable)config.Build(true)).Dispose(), Throws.Nothing);
        }

        [Test]
        public void The_catalog_is_a_service()
        {
            using var runner = new AssetEditorTestRunner([]);

            var catalog = runner.ServiceProvider.GetRequiredService<PluginCatalog>();

            Assert.That(catalog.Plugins, Is.Empty);
        }

        [Test]
        public void Folder_plugins_load_after_their_dependencies()
        {
            var loaded = new List<string>();
            var loader = Loader(CoreServices(), loaded: loaded);
            loader.RegisterBuiltIn(new TestPlugin("builtin"));

            loader.RegisterFolderPlugins([Candidate("c", "b"), Candidate("a"), Candidate("b", "a", "builtin")], new HashSet<string>());

            Assert.That(loaded, Is.EqualTo(new[] { "a", "b", "c" }));
            Assert.That(loader.Records.Select(x => (x.Id, x.Status)), Is.EqualTo(new[]
            {
                ("builtin", PluginStatus.Loaded), ("a", PluginStatus.Loaded), ("b", PluginStatus.Loaded), ("c", PluginStatus.Loaded),
            }));
            Assert.That(loader.Records.Skip(1).Select(x => x.Source), Has.All.EqualTo(PluginSource.Folder));
            Assert.That(loader.Records[1].Folder, Is.EqualTo(@"c:\plugins\a"));
            Assert.That(loader.Records[1].BuiltForVersion, Is.EqualTo("0.79.0"));
            Assert.That(loader.Records[1].Warnings, Is.Empty);
        }

        [Test]
        public void A_dependency_cycle_fails_every_plugin_in_it_and_nothing_else()
        {
            var loaded = new List<string>();
            var loader = Loader(CoreServices(), loaded: loaded);

            loader.RegisterFolderPlugins([Candidate("a", "b"), Candidate("b", "a"), Candidate("c")], new HashSet<string>());

            Assert.That(loaded, Is.EqualTo(new[] { "c" }));
            var a = loader.Records.Single(x => x.Id == "a");
            Assert.That(a.Status, Is.EqualTo(PluginStatus.Failed));
            Assert.That(a.Message, Does.Contain("a → b → a"));
            Assert.That(loader.Records.Single(x => x.Id == "b").Status, Is.EqualTo(PluginStatus.Failed));
            Assert.That(loader.Records.Single(x => x.Id == "c").Status, Is.EqualTo(PluginStatus.Loaded));
        }

        [Test]
        public void A_missing_dependency_fails_the_plugin_and_names_it()
        {
            var loaded = new List<string>();
            var loader = Loader(CoreServices(), loaded: loaded);

            loader.RegisterFolderPlugins([Candidate("a", "not-installed")], new HashSet<string>());

            Assert.That(loaded, Is.Empty);
            Assert.That(loader.Records.Single().Status, Is.EqualTo(PluginStatus.Failed));
            Assert.That(loader.Records.Single().Message, Does.Contain("not-installed"));
        }

        [Test]
        public void A_disabled_plugin_and_those_that_need_it_are_not_loaded()
        {
            var loaded = new List<string>();
            var loader = Loader(CoreServices(), loaded: loaded);

            loader.RegisterFolderPlugins([Candidate("needs-a", "a"), Candidate("a"), Candidate("b")], new HashSet<string> { "a" });

            Assert.That(loaded, Is.EqualTo(new[] { "b" }));
            Assert.That(loader.Records.Single(x => x.Id == "a").Status, Is.EqualTo(PluginStatus.Disabled));
            var dependent = loader.Records.Single(x => x.Id == "needs-a");
            Assert.That(dependent.Status, Is.EqualTo(PluginStatus.Disabled));
            Assert.That(dependent.Message, Does.Contain("a name"));
        }

        [Test]
        public void A_plugin_needing_one_that_failed_fails_too()
        {
            var loader = Loader(CoreServices(), new Dictionary<string, AssetEditorPlugin>
            {
                ["a"] = new TestPlugin("a", register: _ => throw new InvalidOperationException("nope")),
            });

            loader.RegisterFolderPlugins([Candidate("b", "a"), Candidate("a")], new HashSet<string>());

            Assert.That(loader.Records.Select(x => (x.Id, x.Status)), Is.EquivalentTo(new[] { ("a", PluginStatus.Failed), ("b", PluginStatus.Failed) }));
            Assert.That(loader.Records.Single(x => x.Id == "b").Message, Does.Contain("a name"));
        }

        [Test]
        public void A_folder_plugin_whose_class_has_another_id_fails()
        {
            var loader = Loader(CoreServices(), new Dictionary<string, AssetEditorPlugin> { ["a"] = new TestPlugin("not-a") });

            loader.RegisterFolderPlugins([Candidate("a")], new HashSet<string>());

            Assert.That(loader.Records.Single().Status, Is.EqualTo(PluginStatus.Failed));
            Assert.That(loader.Records.Single().Message, Does.Contain("not-a"));
        }

        [Test]
        public void The_first_of_two_folder_plugins_with_one_id_wins_and_a_built_in_id_cannot_be_taken()
        {
            var loaded = new List<string>();
            var loader = Loader(CoreServices(), loaded: loaded);
            loader.RegisterBuiltIn(new TestPlugin("builtin"));

            var second = new PluginCandidate(@"c:\other\a", Candidate("a").Manifest);
            loader.RegisterFolderPlugins([Candidate("a"), second, Candidate("builtin")], new HashSet<string>());

            Assert.That(loaded, Is.EqualTo(new[] { "a" }));
            var failed = loader.Records.Where(x => x.Status == PluginStatus.Failed).ToList();
            Assert.That(failed.Select(x => x.Folder), Is.EquivalentTo(new[] { @"c:\other\a", @"c:\plugins\builtin" }));
        }

        [Test]
        public void An_unreadable_manifest_is_a_failed_plugin_named_after_its_folder()
        {
            var loader = Loader(CoreServices());

            loader.RegisterFolderPlugins([new PluginCandidate(@"c:\plugins\Broken", null, "plugin.json is missing id")], new HashSet<string>());

            var record = loader.Records.Single();
            Assert.That(record.Id, Is.EqualTo("Broken"));
            Assert.That(record.Status, Is.EqualTo(PluginStatus.Failed));
            Assert.That(record.Message, Does.Contain("missing id"));
        }

        [Test]
        public void A_plugin_built_for_another_version_loads_with_a_warning()
        {
            var loader = Loader(CoreServices());
            var old = new PluginCandidate(@"c:\plugins\old", new PluginManifest("old", "Old", "1.0.0", "0.78.0", "old.dll"));

            loader.RegisterFolderPlugins([old, Candidate("same")], new HashSet<string>());

            var record = loader.Records.Single(x => x.Id == "old");
            Assert.That(record.Status, Is.EqualTo(PluginStatus.Loaded));
            Assert.That(record.BuiltForVersion, Is.EqualTo("0.78.0"));
            Assert.That(record.Warnings, Has.One.Contains("0.78.0").And.Contains("0.79.0"));
            Assert.That(loader.Records.Single(x => x.Id == "same").Warnings, Is.Empty);
        }

        [Test]
        public void Plugins_from_the_built_in_folder_are_built_in_and_have_the_running_version()
        {
            var loader = Loader(CoreServices());

            loader.RegisterFolderPlugins([Candidate("shipped")], new HashSet<string>(), PluginSource.BuiltIn);

            var record = loader.Records.Single();
            Assert.That(record.Status, Is.EqualTo(PluginStatus.Loaded));
            Assert.That(record.Source, Is.EqualTo(PluginSource.BuiltIn));
            Assert.That(record.Folder, Is.EqualTo(@"c:\plugins\shipped"), "it has a folder, so it can be turned off");
            Assert.That(record.Version, Is.EqualTo("0.79.0"));
            Assert.That(record.BuiltForVersion, Is.EqualTo("0.79.0"));
            Assert.That(record.Warnings, Is.Empty);
        }

        [Test]
        public void A_user_plugin_can_depend_on_a_built_in_folder_plugin_but_not_take_its_id()
        {
            var loaded = new List<string>();
            var loader = Loader(CoreServices(), loaded: loaded);
            loader.RegisterFolderPlugins([Candidate("audio")], new HashSet<string>(), PluginSource.BuiltIn);

            loader.RegisterFolderPlugins([Candidate("mine", "audio"), Candidate("audio")], new HashSet<string>());

            Assert.That(loaded, Is.EqualTo(new[] { "audio", "mine" }));
            Assert.That(loader.Records.Select(x => (x.Id, x.Source, x.Status)), Is.EquivalentTo(new[]
            {
                ("audio", PluginSource.BuiltIn, PluginStatus.Loaded),
                ("mine", PluginSource.Folder, PluginStatus.Loaded),
                ("audio", PluginSource.Folder, PluginStatus.Failed),
            }));
        }

        [Test]
        public void Turning_off_a_built_in_folder_plugin_turns_off_the_built_in_and_user_plugins_that_need_it()
        {
            var loaded = new List<string>();
            var loader = Loader(CoreServices(), loaded: loaded);
            var disabled = new HashSet<string> { "audio" };

            loader.RegisterFolderPlugins([Candidate("audio"), Candidate("music", "audio"), Candidate("kitbash")], disabled, PluginSource.BuiltIn);
            loader.RegisterFolderPlugins([Candidate("mine", "music")], disabled);

            Assert.That(loaded, Is.EqualTo(new[] { "kitbash" }));
            Assert.That(loader.Records.Where(x => x.Status == PluginStatus.Disabled).Select(x => x.Id), Is.EquivalentTo(new[] { "audio", "music", "mine" }));
        }

        [TestCase("0.79", "0.79.0", true)]
        [TestCase("0.79.0.0", "0.79.0", true)]
        [TestCase("0.78.0", "0.79.0", false)]
        [TestCase("dev", "DEV", true)]
        public void Versions_compare_by_number(string a, string b, bool same)
        {
            Assert.That(PluginLoader.SameVersion(a, b), Is.EqualTo(same));
        }
    }
}
