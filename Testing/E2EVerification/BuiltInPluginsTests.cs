using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using AssetEditor.Hosting.Plugins;
using AssetEditor.Services;
using Editors.Twui;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // The host finds its built-in plugins through BuiltInPlugins.AssemblyNames (inside the exe) and PluginAssemblyNames (in
    // its Plugins folder), which AssetEditor.csproj generates from its ProjectReferences and PluginReferences. This project
    // references every PluginReference too, so they load here by name.
    public class BuiltInPluginsTests
    {
        [Test]
        public void Every_listed_plugin_loads_and_has_a_unique_id()
        {
            var plugins = BuiltInPlugins.Load();

            Assert.That(plugins, Is.Not.Empty);
            Assert.That(plugins.Select(x => x.Info.Id), Is.Unique);
            Assert.That(plugins.Select(x => x.GetType().Assembly.GetName().Name), Is.SubsetOf(BuiltInPlugins.AllAssemblyNames));
        }

        // Every PluginReference is a plugin, and the exe holds only Editors.Shared.Core's
        [Test]
        public void Each_plugin_reference_is_a_plugin_and_the_exe_holds_only_the_shared_editors()
        {
            var inExe = PluginActivator.LoadEach(BuiltInPlugins.AssemblyNames);
            var inFolder = PluginActivator.LoadEach(BuiltInPlugins.PluginAssemblyNames);

            Assert.That(inExe.Select(x => x.AssemblyName), Is.EqualTo(new[] { "Editors.Shared.Core" }));
            Assert.That(inFolder.Select(x => x.AssemblyName), Is.EqualTo(BuiltInPlugins.PluginAssemblyNames));
            Assert.That(inExe.Concat(inFolder).Select(x => x.Error), Has.All.Null);
        }

        // The tests load the built-in plugins by name in list order, and the app loads each after the plugins it depends
        // on. Listing dependencies first keeps both orders the same, and with them the order of menus and startup tasks.
        [Test]
        public void Each_built_in_plugin_is_listed_after_the_plugins_it_references()
        {
            var order = BuiltInPlugins.AllAssemblyNames.ToList();
            var pluginAssemblies = BuiltInPlugins.Load().Select(x => x.GetType().Assembly.GetName().Name!).ToHashSet();

            foreach (var name in order.Where(pluginAssemblies.Contains))
            {
                var referencedPlugins = Assembly.Load(name).GetReferencedAssemblies().Select(x => x.Name!).Where(pluginAssemblies.Contains);
                foreach (var referenced in referencedPlugins)
                    Assert.That(order.IndexOf(referenced), Is.LessThan(order.IndexOf(name)), $"{name} references {referenced}, so {referenced} is listed first");
            }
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

        static IEnumerable<string> ListedAssemblies() => BuiltInPlugins.AllAssemblyNames;

        // This project references the host and every PluginReference, so a plugin here that isn't listed is one the host
        // gets through another project: built and copied, but never loaded
        [Test]
        public void Every_plugin_assembly_in_the_output_folder_is_listed()
        {
            var pluginAssemblies = Directory.GetFiles(AppContext.BaseDirectory, "*.dll")
                .Where(HasPluginAttribute)
                .Select(Path.GetFileNameWithoutExtension)
                .ToList();

            Assert.That(pluginAssemblies, Is.Not.Empty);
            Assert.That(pluginAssemblies, Is.SubsetOf(BuiltInPlugins.AllAssemblyNames));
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

            using var runner = new AppTestRunner();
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
            Assert.That(PluginActivator.CreatePlugin(typeof(BuiltInPluginsTests).Assembly), Is.Null);
        }

        [Test]
        public void An_attribute_naming_a_type_that_is_not_a_plugin_fails_and_names_the_assembly()
        {
            var error = Assert.Throws<InvalidOperationException>(() => PluginActivator.CreatePlugin(typeof(string), "Some.Plugin"));
            Assert.That(error!.Message, Does.Contain("Some.Plugin").And.Contain(typeof(string).FullName));
        }

        [Test]
        public void A_plugin_class_without_a_parameterless_constructor_fails_and_names_the_assembly()
        {
            var error = Assert.Throws<InvalidOperationException>(() => PluginActivator.CreatePlugin(typeof(PluginWithArgument), "Some.Plugin"));
            Assert.That(error!.Message, Does.Contain("Some.Plugin").And.Contain(nameof(PluginWithArgument)));
        }

        [Test]
        public void A_plugin_constructor_that_throws_fails_and_names_the_assembly()
        {
            var error = Assert.Throws<InvalidOperationException>(() => PluginActivator.CreatePlugin(typeof(PluginThatThrows), "Some.Plugin"));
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
