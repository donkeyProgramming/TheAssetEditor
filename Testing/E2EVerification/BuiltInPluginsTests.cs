using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using AssetEditor.Services;
using Editors.Twui;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // The host finds its built-in plugins through BuiltInPlugins.AssemblyNames, which AssetEditor.csproj generates from
    // its own ProjectReferences.
    public class BuiltInPluginsTests
    {
        [Test]
        public void Every_listed_plugin_loads_and_has_a_unique_id()
        {
            var plugins = BuiltInPlugins.Load();

            Assert.That(plugins, Is.Not.Empty);
            Assert.That(plugins.Select(x => x.Info.Id), Is.Unique);
            Assert.That(plugins.Select(x => x.GetType().Assembly.GetName().Name), Is.SubsetOf(BuiltInPlugins.AssemblyNames));
        }

        // A listed assembly that defines a plugin class must name it in [assembly: AssetEditorPlugin]. Without the
        // attribute the assembly is skipped silently, and its services, menus and editors are all missing.
        [TestCaseSource(nameof(ListedAssemblies))]
        public void A_listed_assembly_that_defines_a_plugin_names_it_in_its_attribute(string assemblyName)
        {
            var assembly = Assembly.Load(assemblyName);
            var defined = assembly.GetTypes()
                .Where(x => typeof(AssetEditorPlugin).IsAssignableFrom(x) && x.IsAbstract == false)
                .ToList();
            var named = assembly.GetCustomAttribute<AssetEditorPluginAttribute>()?.PluginType;

            Assert.That(defined, Has.Count.LessThanOrEqualTo(1), "one plugin class per assembly");
            Assert.That(named, Is.EqualTo(defined.SingleOrDefault()));
        }

        static IEnumerable<string> ListedAssemblies() => BuiltInPlugins.AssemblyNames;

        // A plugin the host only references through another project is built and copied, but would never be loaded
        [Test]
        public void Every_plugin_assembly_in_the_output_folder_is_listed()
        {
            var pluginAssemblies = Directory.GetFiles(AppContext.BaseDirectory, "*.dll")
                .Where(HasPluginAttribute)
                .Select(Path.GetFileNameWithoutExtension)
                .ToList();

            Assert.That(pluginAssemblies, Is.Not.Empty);
            Assert.That(pluginAssemblies, Is.SubsetOf(BuiltInPlugins.AssemblyNames));
        }

        // Each plugin exposes its editors' ids as static fields, and those are the editors that get registered
        [Test]
        public void The_registered_editors_are_the_ones_the_plugins_declare()
        {
            var declared = BuiltInPlugins.Load()
                .SelectMany(x => x.GetType().GetFields(BindingFlags.Public | BindingFlags.Static))
                .Where(x => x.FieldType == typeof(EditorId))
                .Select(x => (EditorId)x.GetValue(null)!)
                .ToList();
            // The Twui editor only registers when a debugger is attached
            if (Debugger.IsAttached == false)
                declared.Remove(TwuiPlugin.TwuiEditor);

            var runner = new AssetEditorTestRunner();
            var registered = runner.ServiceProvider.GetRequiredService<IEditorDatabase>().GetEditorInfos().Select(x => x.Id);

            Assert.That(registered, Is.EquivalentTo(declared));
        }

        // The host only reaches editors through the plugin contract. The compiler drops a ProjectReference the host's
        // code never uses, so a reference here means host code uses an editor type directly, and that editor can't
        // become a plugin loaded from a folder.
        [Test]
        public void The_host_assembly_references_no_editor_assembly()
        {
            // AssemblyNames also lists the core projects, so only the ones that declare a plugin count
            var pluginAssemblies = BuiltInPlugins.Load().Select(x => x.GetType().Assembly.GetName().Name!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var referenced = typeof(AssetEditor.App).Assembly.GetReferencedAssemblies().Select(x => x.Name!).ToList();

            Assert.That(pluginAssemblies, Is.Not.Empty);
            Assert.That(referenced, Is.Not.Empty);
            Assert.That(referenced.Where(x => pluginAssemblies.Contains(x)
                || x.StartsWith("Editors.", StringComparison.OrdinalIgnoreCase)
                || x.StartsWith("Editor.", StringComparison.OrdinalIgnoreCase)), Is.Empty);
        }

        [Test]
        public void An_assembly_without_the_attribute_has_no_plugin()
        {
            Assert.That(BuiltInPlugins.CreatePlugin(typeof(BuiltInPluginsTests).Assembly), Is.Null);
        }

        [Test]
        public void An_attribute_naming_a_type_that_is_not_a_plugin_fails_and_names_the_assembly()
        {
            var error = Assert.Throws<InvalidOperationException>(() => BuiltInPlugins.CreatePlugin(typeof(string), "Some.Plugin"));
            Assert.That(error!.Message, Does.Contain("Some.Plugin").And.Contain(typeof(string).FullName));
        }

        [Test]
        public void A_plugin_class_without_a_parameterless_constructor_fails_and_names_the_assembly()
        {
            var error = Assert.Throws<InvalidOperationException>(() => BuiltInPlugins.CreatePlugin(typeof(PluginWithArgument), "Some.Plugin"));
            Assert.That(error!.Message, Does.Contain("Some.Plugin").And.Contain(nameof(PluginWithArgument)));
        }

        [Test]
        public void A_plugin_constructor_that_throws_fails_and_names_the_assembly()
        {
            var error = Assert.Throws<InvalidOperationException>(() => BuiltInPlugins.CreatePlugin(typeof(PluginThatThrows), "Some.Plugin"));
            Assert.That(error!.Message, Does.Contain("Some.Plugin").And.Contain(nameof(PluginThatThrows)));
            Assert.That(error.InnerException, Is.TypeOf<NotSupportedException>());
        }

        public class PluginThatThrows : AssetEditorPlugin
        {
            public PluginThatThrows() => throw new NotSupportedException("broken plugin");

            public override PluginInfo Info => new("throws", "Throws");
        }

        public class PluginWithArgument(string id) : AssetEditorPlugin
        {
            public override PluginInfo Info => new(id, id);
        }

        // Reads the assembly's attributes from its metadata, so the test loads nothing it scans
        static bool HasPluginAttribute(string path)
        {
            try
            {
                using var pe = new PEReader(File.OpenRead(path));
                if (pe.HasMetadata == false)
                    return false;

                var metadata = pe.GetMetadataReader();
                if (metadata.IsAssembly == false)
                    return false;

                foreach (var handle in metadata.GetAssemblyDefinition().GetCustomAttributes())
                {
                    var constructor = metadata.GetCustomAttribute(handle).Constructor;
                    if (constructor.Kind != HandleKind.MemberReference)
                        continue;

                    var parent = metadata.GetMemberReference((MemberReferenceHandle)constructor).Parent;
                    if (parent.Kind != HandleKind.TypeReference)
                        continue;

                    var type = metadata.GetTypeReference((TypeReferenceHandle)parent);
                    if (metadata.GetString(type.Namespace) == typeof(AssetEditorPluginAttribute).Namespace && metadata.GetString(type.Name) == nameof(AssetEditorPluginAttribute))
                        return true;
                }

                return false;
            }
            catch (BadImageFormatException)
            {
                return false;
            }
        }
    }
}
