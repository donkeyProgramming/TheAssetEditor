using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

namespace Shared.CoreTest.Plugins
{
    public class PanelRegistryTests
    {
        class PanelViewModel { }
        class OtherPanelViewModel { }

        [Test]
        public void Panels_keep_their_order_and_their_view_models_are_scoped()
        {
            var services = new ServiceCollection();
            services.AddSingleton<PanelRegistry>();
            var registrar = new PluginRegistrar(services, "test");

            registrar.AddPanel<PanelViewModel, UserControl>("first", "Key.First");
            registrar.AddPanel<OtherPanelViewModel, TextBlock>("second", "Key.Second");
            var provider = services.BuildServiceProvider();

            var panels = provider.GetRequiredService<PanelRegistry>().Panels;
            Assert.That(panels.Select(x => x.Id), Is.EqualTo(new[] { "first", "second" }));
            Assert.That(panels[1].LanguageKey, Is.EqualTo("Key.Second"));
            Assert.That(panels[1].ViewType, Is.EqualTo(typeof(TextBlock)));
            Assert.That(registrar.Panels, Is.EqualTo(panels));
            Assert.That(services.Single(x => x.ServiceType == typeof(PanelViewModel)).Lifetime, Is.EqualTo(ServiceLifetime.Scoped));
        }

        [Test]
        public void A_view_model_the_plugin_registered_itself_keeps_its_lifetime()
        {
            var services = new ServiceCollection();
            services.AddTransient<PanelViewModel>();

            new PluginRegistrar(services, "test").AddPanel<PanelViewModel, UserControl>("panel", "Key");

            Assert.That(services.Single(x => x.ServiceType == typeof(PanelViewModel)).Lifetime, Is.EqualTo(ServiceLifetime.Transient));
        }

        [TestCase(" ", "Key")]
        [TestCase("panel", "")]
        public void A_missing_id_or_key_is_refused(string id, string key)
        {
            var registrar = new PluginRegistrar(new ServiceCollection(), "test");
            Assert.Throws<ArgumentException>(() => registrar.AddPanel<PanelViewModel, UserControl>(id, key));
        }

        [Test]
        public void One_plugin_reusing_a_panel_id_is_refused()
        {
            var registrar = new PluginRegistrar(new ServiceCollection(), "test");
            registrar.AddPanel<PanelViewModel, UserControl>("panel", "Key");

            var e = Assert.Throws<InvalidOperationException>(() => registrar.AddPanel<OtherPanelViewModel, UserControl>("panel", "Key"));
            Assert.That(e!.Message, Does.Contain("panel"));
        }
    }
}
