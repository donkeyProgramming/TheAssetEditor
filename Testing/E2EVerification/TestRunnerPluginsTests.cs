using System.Reflection;
using Editors.Audio;
using Editors.CscEditor;
using Editors.MusicDatEditor;
using Editors.Reports;
using Editors.Shared.Core;
using Editor.VisualSkeletonEditor;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // AssetEditorTestRunner can boot core plus chosen plugins, so an editor's tests run without the other editors
    public class TestRunnerPluginsTests
    {
        [Test]
        public void Booting_one_plugin_registers_only_its_editors()
        {
            using var runner = new AssetEditorTestRunner([new CscEditorPlugin()]);

            Assert.That(RegisteredEditors(runner), Is.EquivalentTo(DeclaredEditors(typeof(CscEditorPlugin))));
            Assert.That(PluginLanguageOwners(runner), Is.EquivalentTo(new[] { "csc-editor" }));
        }

        // The Skeleton Tool is built on Editors.Shared.Core, so its plugin comes too
        [Test]
        public void Booting_one_plugin_also_boots_the_plugins_it_references()
        {
            using var runner = new AssetEditorTestRunner([new SkeletonEditorPlugin()]);

            var expected = DeclaredEditors(typeof(SkeletonEditorPlugin)).Concat(DeclaredEditors(typeof(SharedEditorsPlugin)));
            Assert.That(RegisteredEditors(runner), Is.EquivalentTo(expected));
            Assert.That(PluginLanguageOwners(runner), Is.EqualTo(new[] { "shared-editors", "skeleton-tool" }));
        }

        [Test]
        public void A_plugins_dependencies_come_before_it()
        {
            var musicDat = new MusicDatEditorPlugin();
            var plugins = AssetEditorTestRunner.WithDependencies([musicDat]);
            var types = plugins.Select(x => x.GetType()).ToList();

            Assert.That(types, Does.Contain(typeof(AudioPlugin)));
            Assert.That(types, Does.Contain(typeof(AudioExplorerPlugin)));
            Assert.That(types, Is.Unique);
            Assert.That(plugins[^1], Is.SameAs(musicDat), "the plugin passed in is used, after its dependencies");
            Assert.That(types.IndexOf(typeof(AudioPlugin)), Is.LessThan(types.IndexOf(typeof(AudioExplorerPlugin))));
            Assert.That(types.IndexOf(typeof(AudioExplorerPlugin)), Is.LessThan(types.IndexOf(typeof(MusicDatEditorPlugin))));
        }

        [Test]
        public void A_plugin_passed_in_twice_or_as_a_dependency_is_added_once()
        {
            var shared = new SharedEditorsPlugin();
            var plugins = AssetEditorTestRunner.WithDependencies([new SkeletonEditorPlugin(), shared, new ReportsPlugin()]);

            Assert.That(plugins.Select(x => x.Info.Id), Is.Unique);
            Assert.That(plugins.OfType<SharedEditorsPlugin>().Single(), Is.Not.SameAs(shared), "the Skeleton Tool pulled in its own copy first");
        }

        static IEnumerable<EditorId> RegisteredEditors(AssetEditorTestRunner runner) =>
            runner.ServiceProvider.GetRequiredService<IEditorDatabase>().GetEditorInfos().Select(x => x.Id);

        static IEnumerable<string> PluginLanguageOwners(AssetEditorTestRunner runner) =>
            runner.ServiceProvider.GetServices<LanguageResources>().Select(x => x.Owner);

        static IEnumerable<EditorId> DeclaredEditors(Type plugin) => plugin
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(x => x.FieldType == typeof(EditorId))
            .Select(x => (EditorId)x.GetValue(null)!);
    }
}
