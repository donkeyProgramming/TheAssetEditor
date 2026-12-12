using System.Reflection;
using AssetEditor.Hosting;
using AssetEditor.Services;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Commands;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // Loads the real HelloEditor sample from a plugin folder, as a user's installed plugin would be. The host doesn't
    // reference it; this project builds it first (ReferenceOutputAssembly="false") and copies its DLL into a temporary
    // Plugins folder with a hand-written plugin.json. An assembly loads once per process, so every test here shares one
    // runner.
    public class FolderPluginTests
    {
        static readonly EditorId HelloTextEditor = new("Hello_Editor");
        static readonly EditorId HelloSceneEditor = new("Hello_Scene_Editor");

        string _pluginsFolder = null!;
        string _helloFolder = null!;
        AssetEditorTestRunner _runner = null!;

        const string FolderPrefix = "AeFolderPlugins_";

        [OneTimeSetUp]
        public void LoadHelloFromAFolder()
        {
            DeleteFoldersEarlierRunsLeft();
            _pluginsFolder = Path.Combine(Path.GetTempPath(), FolderPrefix + Guid.NewGuid().ToString("N"));
            _helloFolder = Path.Combine(_pluginsFolder, "Hello");
            Directory.CreateDirectory(_helloFolder);

            // Only the plugin's own DLL: the core assemblies it references are the host's
            File.Copy(HelloEditorBuild(), Path.Combine(_helloFolder, "Editors.HelloEditor.dll"));
            File.WriteAllText(Path.Combine(_helloFolder, PluginManifest.FileName), """
                {
                  "id": "hello",
                  "name": "Hello Editor",
                  "version": "1.2.3",
                  "assetEditorVersion": "0.1.0",
                  "entryAssembly": "Editors.HelloEditor.dll",
                  "dependsOn": [ "shared-editors" ]
                }
                """);

            _runner = new AppTestRunner([_pluginsFolder]);
        }

        // The plugin DLL stays loaded, and so locked, until the process ends, so this run's folders can't always go now.
        // The next run deletes them
        [OneTimeTearDown]
        public void DeleteThePluginsFolder()
        {
            _runner?.Dispose();
            TryDelete(_pluginsFolder);
        }

        static void DeleteFoldersEarlierRunsLeft()
        {
            foreach (var folder in Directory.GetDirectories(Path.GetTempPath(), FolderPrefix + "*"))
                TryDelete(folder);
        }

        static void TryDelete(string folder)
        {
            try { Directory.Delete(folder, true); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { }
        }

        static string HelloEditorBuild()
        {
            var configuration = typeof(FolderPluginTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && Directory.Exists(Path.Combine(directory.FullName, "Samples", "HelloEditor")) == false)
                directory = directory.Parent;
            Assert.That(directory, Is.Not.Null, "the repo root, above " + AppContext.BaseDirectory);

            var path = Path.Combine(directory!.FullName, "Samples", "HelloEditor", "Editors.HelloEditor", "bin", configuration, "net10.0-windows", "Editors.HelloEditor.dll");
            Assert.That(File.Exists(path), Is.True, path + " is built before this project");
            return path;
        }

        [Test]
        public void It_is_listed_as_a_loaded_folder_plugin_built_for_another_version()
        {
            var hello = _runner.ServiceProvider.GetRequiredService<PluginCatalog>().Plugins.Single(x => x.Id == "hello");

            Assert.That(hello.Status, Is.EqualTo(PluginStatus.Loaded), hello.Message);
            Assert.That(hello.Source, Is.EqualTo(PluginSource.Folder));
            Assert.That(hello.Folder, Is.EqualTo(Path.GetFullPath(_helloFolder)));
            Assert.That(hello.Version, Is.EqualTo("1.2.3"));
            Assert.That(hello.BuiltForVersion, Is.EqualTo("0.1.0"));
            Assert.That(hello.Warnings, Has.One.Contains("0.1.0"));
        }

        [Test]
        public void It_loads_from_its_folder_and_binds_to_the_hosts_core_assemblies()
        {
            var editor = _runner.ServiceProvider.GetRequiredService<IEditorDatabase>().GetEditorInfos().Single(x => x.Id == HelloTextEditor);
            var pluginAssembly = editor.ViewModel.Assembly;

            Assert.That(Path.GetDirectoryName(pluginAssembly.Location), Is.EqualTo(Path.GetFullPath(_helloFolder)));
            var shared = pluginAssembly.GetReferencedAssemblies().Single(x => x.Name == "Shared.Core");
            Assert.That(AppDomain.CurrentDomain.GetAssemblies().Where(x => x.GetName().Name == shared.Name), Has.Exactly(1).Items);
        }

        [Test]
        public void Its_strings_merge_with_the_hosts()
        {
            var localization = _runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localization.LoadLanguage("en");

            Assert.That(localization.Get(EditorNames.LanguageKey(HelloTextEditor)), Is.EqualTo("Hello Editor"));
        }

        [Test]
        public void Its_text_editor_opens()
        {
            var opened = _runner.CommandFactory.Create<OpenEditorCommand>().Execute(HelloTextEditor);

            Assert.That(opened.GetType().FullName, Is.EqualTo("Editors.HelloEditor.TextEditor.HelloTextViewModel"));
        }

        [Test]
        public void Its_3D_editor_opens_with_its_own_component()
        {
            _runner.CreateCaContainer();
            var opened = _runner.CommandFactory.Create<OpenEditorCommand>().Execute(HelloSceneEditor);
            var game = (WpfGameMock)_runner.ScopeRepository.GetRequiredService<IWpfGame>(opened);

            Assert.That(game.Components.Select(x => x.GetType().FullName), Does.Contain("Editors.HelloEditor.SceneEditor.HelloCubeComponent"));
        }

        [Test]
        public void A_second_copy_in_another_folder_fails_without_stopping_startup()
        {
            var copy = Path.Combine(_pluginsFolder + "_copy", "HelloAgain");
            Directory.CreateDirectory(copy);
            File.Copy(Path.Combine(_helloFolder, "Editors.HelloEditor.dll"), Path.Combine(copy, "Editors.HelloEditor.dll"));
            File.WriteAllText(Path.Combine(copy, PluginManifest.FileName), """
                { "id": "hello-again", "name": "Hello Again", "version": "1.0.0", "assetEditorVersion": "0.79.0", "entryAssembly": "Editors.HelloEditor.dll" }
                """);

            try
            {
                var config = new DependencyInjectionConfig(AssetEditorHost.CreateSetup(), false, pluginSearchPaths: [copy]);
                using var provider = (IDisposable)config.Build(false);

                var again = config.Catalog.Plugins.Single(x => x.Id == "hello-again");
                Assert.That(again.Status, Is.EqualTo(PluginStatus.Failed));
                Assert.That(again.Message, Does.Contain("already loaded"));
            }
            finally
            {
                TryDelete(_pluginsFolder + "_copy");
            }
        }
    }
}
