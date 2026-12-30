using System.Reflection;
using AssetEditor.Hosting.Plugins;
using AssetEditor.Services;
using Shared.Core.Events;
using Shared.Core.Plugins;

namespace E2EVerification
{
    // Each PluginReference's Editors\Plugin.props mirrors its build into Plugins\<PluginId>\ in the host's own output
    // folder, which is where AssetEditor loads its built-in plugins from, and what publishing copies. These read that
    // folder, not this test's bin folder.
    public class BuiltInPluginFolderTests
    {
        static string HostOutputFolder()
        {
            var path = typeof(BuiltInPluginFolderTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .SingleOrDefault(x => x.Key == "HostOutputFolder")?.Value;
            Assert.That(path, Is.Not.Null.And.Not.Empty, "Test.E2EVerification.csproj didn't record the host's output folder");
            return path!;
        }

        static string PluginsFolder() => Path.Combine(HostOutputFolder(), "Plugins");

        static IReadOnlyList<PluginCandidate> FindAll()
        {
            var (found, missing) = PluginDiscovery.FindBuiltIn(PluginsFolder(), BuiltInPlugins.PluginAssemblyNames);
            Assert.That(missing, Is.Empty, $"Not in {PluginsFolder()}");
            Assert.That(found.Select(x => x.Error), Has.All.Null);
            return found;
        }

        [Test]
        public void Every_plugin_reference_has_a_folder_whose_manifest_matches_its_plugin_class()
        {
            foreach (var candidate in FindAll())
            {
                var manifest = candidate.Manifest!;
                var plugin = PluginActivator.CreatePlugin(Assembly.Load(Path.GetFileNameWithoutExtension(manifest.EntryAssembly)))!;

                Assert.That(manifest.Id, Is.EqualTo(plugin.Info.Id), manifest.EntryAssembly);
                Assert.That(manifest.Name, Is.EqualTo(plugin.Info.Name), manifest.EntryAssembly);
                Assert.That(Path.GetFileName(candidate.Folder), Is.EqualTo(manifest.Id));
                Assert.That(manifest.AssetEditorVersion, Is.EqualTo(AssetEditorHost.Version));
            }
        }

        // A subscriber on the global hub outlives its editor unless it unregisters. The Audio Editor's file list didn't, so
        // every one ever opened kept rebuilding its tree. An editor's own IEventHub gets the same events and is cleaned up.
        [Test]
        public void No_plugin_class_takes_the_global_event_hub()
        {
            var users = FindAll()
                .SelectMany(x => Assembly.Load(Path.GetFileNameWithoutExtension(x.Manifest!.EntryAssembly)).GetTypes())
                .Where(x => x.GetConstructors().SelectMany(c => c.GetParameters()).Any(p => p.ParameterType == typeof(IGlobalEventHub)))
                .Select(x => x.FullName);

            Assert.That(users, Is.Empty);
        }

        // Settings > Plugins shows each plugin's description, and a Documentation button for its help page, which for a
        // built-in plugin is one of the pages in the host's docs folder
        [Test]
        public void Every_plugin_has_a_description_and_any_help_page_it_names_exists()
        {
            foreach (var candidate in FindAll())
            {
                var manifest = candidate.Manifest!;
                Assert.That(manifest.Description, Is.Not.Null.And.Not.Empty, $"{manifest.Id}: set PluginDescription in its csproj");

                if (manifest.HelpPage == null)
                    continue;
                // The built-in plugins' pages are in AssetEditor's docs folder, beside their Plugins folder
                var helpPage = PluginLoader.ResolveHelpPage(manifest.HelpPage, candidate.Folder, Path.GetDirectoryName(PluginsFolder()));
                Assert.That(helpPage, Is.Not.Null, $"{manifest.Id}: {manifest.HelpPage} isn't a document in AssetEditor's folder");
                Assert.That(File.Exists(helpPage), Is.True, $"{manifest.Id}: {helpPage}");
            }
        }

        // Plugin.props fills dependsOn from the plugin projects a plugin references, so the plugin whose code it uses
        // loads first, and turning that one off turns this one off too. MSBuild passes on project references, so that
        // includes the plugins those plugins reference.
        [Test]
        public void Each_plugin_depends_on_the_plugins_it_references()
        {
            var candidates = FindAll();
            var idByAssembly = candidates.ToDictionary(x => Path.GetFileNameWithoutExtension(x.Manifest!.EntryAssembly), x => x.Manifest!.Id);

            IEnumerable<string> ReferencedPluginAssemblies(string assemblyName) => Assembly.Load(assemblyName).GetReferencedAssemblies()
                .Select(x => x.Name!)
                .Where(idByAssembly.ContainsKey)
                .SelectMany(x => ReferencedPluginAssemblies(x).Prepend(x));

            foreach (var candidate in candidates)
            {
                var name = Path.GetFileNameWithoutExtension(candidate.Manifest!.EntryAssembly);
                var referenced = ReferencedPluginAssemblies(name).Distinct().Select(x => idByAssembly[x]);

                Assert.That(candidate.Manifest.DependsOn, Is.EquivalentTo(referenced), name);
            }

            Assert.That(idByAssembly.Values.Where(x => candidates.Any(c => c.Manifest!.DependsOn.Contains(x))),
                Is.EquivalentTo(new[] { "audio", "kitbash", "meta-editor", "texture-import-export" }), "the plugins other plugins use");
        }

        // The Export window is core and exporters are plugins, so Kitbash's Quick Export offers whichever are turned on.
        // Turning glTF off must not turn Kitbash off with it.
        [Test]
        public void Kitbash_does_not_depend_on_the_gltf_plugin()
        {
            var kitbash = FindAll().Single(x => x.Manifest!.Id == "kitbash").Manifest!;

            Assert.That(kitbash.DependsOn, Does.Not.Contain("gltf"));
            Assert.That(Assembly.Load(Path.GetFileNameWithoutExtension(kitbash.EntryAssembly)).GetReferencedAssemblies().Select(x => x.Name),
                Does.Not.Contain("Editors.GltfImportExport"));
        }

        // One copy of each assembly: core ones are beside the exe (inside it, once published), and a plugin's own ones
        // are only in its folder, so a plugin that uses another plugin's code or packages gets them from there
        [Test]
        public void No_assembly_is_in_two_plugin_folders_or_beside_the_exe()
        {
            var besideExe = Directory.GetFiles(HostOutputFolder(), "*.dll").Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var candidate in FindAll())
            {
                // Native DLLs for each runtime are under runtimes\<rid>\native\, and the same name for two runtimes is fine
                foreach (var dll in Directory.GetFiles(candidate.Folder, "*.dll").Select(Path.GetFileName))
                {
                    Assert.That(besideExe, Does.Not.Contain(dll), $"{candidate.Id} has a copy of {dll}, which is beside the exe");
                    Assert.That(seen.TryAdd(dll!, candidate.Id), Is.True, $"{dll} is in both {candidate.Id} and {seen.GetValueOrDefault(dll!)}");
                }
            }
        }
    }
}
