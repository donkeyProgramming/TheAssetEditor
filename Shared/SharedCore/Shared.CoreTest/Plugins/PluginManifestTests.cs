using Shared.Core.Plugins;

namespace Shared.CoreTest.Plugins
{
    public class PluginManifestTests
    {
        [Test]
        public void Parse_reads_every_field()
        {
            var manifest = PluginManifest.Parse("""
                {
                  "id": "hello",
                  "name": "Hello Editor",
                  "version": "1.2.0",
                  "assetEditorVersion": "0.79.0",
                  "entryAssembly": "Editors.HelloEditor.dll",
                  "dependsOn": [ "audio" ]
                }
                """);

            Assert.That(manifest, Is.EqualTo(new PluginManifest("hello", "Hello Editor", "1.2.0", "0.79.0", "Editors.HelloEditor.dll") { DependsOn = manifest.DependsOn }));
            Assert.That(manifest.DependsOn, Is.EqualTo(new[] { "audio" }));
        }

        [Test]
        public void Parse_reads_the_optional_description_author_and_help_page()
        {
            var manifest = PluginManifest.Parse("""
                {
                  "id": "hello", "name": "Hello Editor", "version": "1.2.0", "assetEditorVersion": "0.79.0", "entryAssembly": "Editors.HelloEditor.dll",
                  "description": "Says hello", "author": "Someone", "helpPage": "docs\\hello.html"
                }
                """);

            Assert.That(manifest.Description, Is.EqualTo("Says hello"));
            Assert.That(manifest.Author, Is.EqualTo("Someone"));
            Assert.That(manifest.HelpPage, Is.EqualTo(@"docs\hello.html"));
        }

        [Test]
        public void Parse_without_dependencies_gives_an_empty_list()
        {
            var manifest = PluginManifest.Parse("""{ "id": "a", "name": "A", "version": "1", "assetEditorVersion": "0.79.0", "entryAssembly": "A.dll" }""");

            Assert.That(manifest.DependsOn, Is.Empty);
        }

        [Test]
        public void Parse_names_the_missing_fields()
        {
            var error = Assert.Throws<InvalidDataException>(() => PluginManifest.Parse("""{ "id": "a", "version": "1" }"""));

            Assert.That(error!.Message, Does.Contain("name").And.Contain("assetEditorVersion").And.Contain("entryAssembly"));
        }

        [Test]
        public void Parse_rejects_broken_json()
        {
            Assert.Throws<InvalidDataException>(() => PluginManifest.Parse("{ \"id\": "));
        }

        [Test]
        public void ToJson_round_trips()
        {
            var manifest = new PluginManifest("hello", "Hello Editor", "1.0.0", "0.79.0", "Editors.HelloEditor.dll", ["audio"]);

            var read = PluginManifest.Parse(manifest.ToJson());

            Assert.That(read.Id, Is.EqualTo("hello"));
            Assert.That(read.DependsOn, Is.EqualTo(new[] { "audio" }));
            Assert.That(manifest.ToJson(), Does.Contain("\"assetEditorVersion\""));
        }
    }
}
