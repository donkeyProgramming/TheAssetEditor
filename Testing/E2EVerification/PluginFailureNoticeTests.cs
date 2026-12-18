using AssetEditor.Hosting;
using AssetEditor.Services;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;

namespace E2EVerification
{
    // A plugin that fails to load is named at startup, not only marked Failed under Settings > Plugins
    public class PluginFailureNoticeTests
    {
        class ThrowingPlugin : AssetEditorPlugin
        {
            public override PluginInfo Info => new("throwing", "Throwing plugin");
            public override void ConfigureServices(IServiceCollection services) => throw new InvalidOperationException("can't register\nsecond line");
            public override void Register(IPluginRegistrar registrar) { }
        }

        class WorkingPlugin : AssetEditorPlugin
        {
            public override PluginInfo Info => new("working", "Working plugin");
            public override void Register(IPluginRegistrar registrar) { }
        }

        [Test]
        public void A_plugin_that_failed_to_load_is_named_with_the_first_line_of_why()
        {
            var services = new DependencyInjectionConfig(null, loadResources: false, plugins: [new ThrowingPlugin(), new WorkingPlugin()]).Build(false);
            using var _ = services as IDisposable;

            var lines = PluginFailureNotice.FailedPluginLines(services.GetRequiredService<PluginCatalog>());

            Assert.That(lines, Does.StartWith("Throwing plugin "));
            Assert.That(lines, Does.Contain("can't register"));
            Assert.That(lines, Does.Not.Contain("second line"));
            Assert.That(lines, Does.Not.Contain("Working plugin"));
        }

        [Test]
        public void Nothing_is_said_when_every_plugin_loaded()
        {
            var services = new DependencyInjectionConfig(null, loadResources: false, plugins: [new WorkingPlugin()]).Build(false);
            using var _ = services as IDisposable;

            Assert.That(PluginFailureNotice.FailedPluginLines(services.GetRequiredService<PluginCatalog>()), Is.Null);
        }
    }
}
