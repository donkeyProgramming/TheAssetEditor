using Editors.KitbasherEditor.UvEditor;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Services;

namespace Test.UvEditor
{
    [TestFixture]
    public class UvEditorServiceRegistrationTests
    {
        [Test]
        public void AddUvEditor_RegistersCommandAndLanguageResources()
        {
            var services = new ServiceCollection();

            services.AddUvEditor();

            Assert.That(services.Any(x => x.ServiceType == typeof(OpenUvEditorCommand)), Is.True);
            Assert.That(services.Any(x => x.ServiceType == typeof(LanguageResources)), Is.True);
        }

        [Test]
        public void UvEditorAssembly_EmbedsEnglishLanguageFile()
        {
            var assembly = typeof(UvEditorServiceRegistration).Assembly;

            Assert.That(assembly.GetManifestResourceNames(), Does.Contain("Language_En.json"));
        }
    }
}
