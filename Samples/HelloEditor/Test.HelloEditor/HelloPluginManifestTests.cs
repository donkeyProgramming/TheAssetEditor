using System.Reflection;
using Editors.HelloEditor;
using Shared.Core.Plugins;

namespace Test.HelloEditor
{
    // Editors/Plugin.props builds the sample as a folder plugin. These read its own build output, which
    // Test.HelloEditor.csproj names in an AssemblyMetadata attribute, not this test's bin folder.
    public class HelloPluginManifestTests
    {
        static string PluginOutputFolder()
        {
            var path = typeof(HelloPluginManifestTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .SingleOrDefault(x => x.Key == "HelloPluginOutputFolder")?.Value;
            Assert.That(path, Is.Not.Null.And.Not.Empty, "Test.HelloEditor.csproj didn't record the plugin's output folder");
            return path!;
        }

        static PluginManifest ReadManifest()
        {
            var file = Path.Combine(PluginOutputFolder(), PluginManifest.FileName);
            Assert.That(File.Exists(file), Is.True, $"No {PluginManifest.FileName} in {PluginOutputFolder()}");
            return PluginManifest.Parse(File.ReadAllText(file));
        }

        [Test]
        public void The_manifest_matches_the_plugin_class()
        {
            var manifest = ReadManifest();

            Assert.That(manifest.Id, Is.EqualTo(new HelloPlugin().Info.Id));
            Assert.That(manifest.Name, Is.EqualTo("Hello Editor"));
            Assert.That(manifest.EntryAssembly, Is.EqualTo(Path.GetFileName(typeof(HelloPlugin).Assembly.Location)));
            Assert.That(manifest.DependsOn, Is.Empty);
        }

        [Test]
        public void The_manifest_names_the_AssetEditor_version_it_was_built_against()
        {
            var hostVersion = typeof(AssetEditor.App).Assembly.GetName().Version!.ToString(3);

            Assert.That(ReadManifest().AssetEditorVersion, Is.EqualTo(hostVersion));
        }

        // The host has the core assemblies, so a plugin folder doesn't carry copies of them. Checked against what the
        // plugin references rather than "only one DLL", so a stale file an incremental build left behind can't fail it
        [Test]
        public void The_output_has_no_core_assemblies()
        {
            var assemblies = Directory.GetFiles(PluginOutputFolder(), "*.dll").Select(Path.GetFileName).ToList();
            var referenced = typeof(HelloPlugin).Assembly.GetReferencedAssemblies().Select(x => x.Name + ".dll").ToList();
            Assert.That(referenced, Does.Contain("Shared.Core.dll"), "precondition: the plugin references the core it must not copy");

            Assert.That(assemblies, Does.Contain("Editors.HelloEditor.dll"));
            Assert.That(assemblies.Intersect(referenced, StringComparer.OrdinalIgnoreCase), Is.Empty);
        }
    }
}
