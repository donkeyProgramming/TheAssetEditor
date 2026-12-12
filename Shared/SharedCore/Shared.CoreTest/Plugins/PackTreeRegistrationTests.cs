using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;

namespace Shared.CoreTest.Plugins
{
    public class PackTreeRegistrationTests
    {
        const string Icon = "file:///c:/icons/hello.png";

        [Test]
        public void A_file_icon_is_registered_with_its_extension_in_lower_case()
        {
            var services = new ServiceCollection();
            var registrar = new PluginRegistrar(services, "test");

            registrar.AddFileIcon(" .Hello.XML ", Icon);

            var registration = services.BuildServiceProvider().GetServices<FileIconRegistration>().Single();
            Assert.That(registration, Is.EqualTo(new FileIconRegistration("test", ".hello.xml", Icon)));
            Assert.That(registrar.FileIcons, Is.EqualTo(new[] { registration }));
        }

        [TestCase("")]
        [TestCase("hello")]
        [TestCase(".")]
        public void A_file_icon_needs_an_extension_that_starts_with_a_dot(string extension)
        {
            var registrar = new PluginRegistrar(new ServiceCollection(), "test");
            Assert.Throws<ArgumentException>(() => registrar.AddFileIcon(extension, Icon));
        }

        [TestCase("Icons/hello.png")]
        [TestCase("/Icons/hello.png")]
        [TestCase(@"Icons\hello.png")]
        public void A_file_icon_path_is_found_in_the_plugins_assembly(string path)
        {
            var registrar = new PluginRegistrar(new ServiceCollection(), "test", "Editors.Hello");
            registrar.AddFileIcon(".hello", path);
            Assert.That(registrar.FileIcons.Single().Icon, Is.EqualTo("pack://application:,,,/Editors.Hello;component/Icons/hello.png"));
        }

        [Test]
        public void A_file_icon_path_needs_the_plugins_assembly()
        {
            var registrar = new PluginRegistrar(new ServiceCollection(), "test");
            Assert.Throws<ArgumentException>(() => registrar.AddFileIcon(".hello", "Icons/hello.png"));
            Assert.Throws<ArgumentException>(() => registrar.AddFileIcon(".hello", " "));
        }

        [Test]
        public void A_new_file_template_is_registered()
        {
            var services = new ServiceCollection();
            var registrar = new PluginRegistrar(services, "test");

            registrar.AddNewFileTemplate("Hello.NewFile", ".HELLO", () => [1, 2, 3], defaultName: " greeting ");

            var template = services.BuildServiceProvider().GetServices<NewFileTemplate>().Single();
            Assert.That(template.PluginId, Is.EqualTo("test"));
            Assert.That(template.LanguageKey, Is.EqualTo("Hello.NewFile"));
            Assert.That(template.Extension, Is.EqualTo(".hello"));
            Assert.That(template.DefaultName, Is.EqualTo("greeting"));
            Assert.That(template.CreateContent(), Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(registrar.NewFileTemplates, Is.EqualTo(new[] { template }));
        }

        [Test]
        public void A_new_file_template_needs_a_language_key_and_an_extension()
        {
            var registrar = new PluginRegistrar(new ServiceCollection(), "test");
            Assert.Throws<ArgumentException>(() => registrar.AddNewFileTemplate("", ".hello", () => []));
            Assert.Throws<ArgumentException>(() => registrar.AddNewFileTemplate("Hello.NewFile", "hello", () => []));
        }

        [Test]
        public void A_new_file_template_without_a_default_name_suggests_new()
        {
            var registrar = new PluginRegistrar(new ServiceCollection(), "test");
            registrar.AddNewFileTemplate("Hello.NewFile", ".hello", () => [], defaultName: " ");
            Assert.That(registrar.NewFileTemplates.Single().DefaultName, Is.EqualTo("new"));
        }
    }
}
