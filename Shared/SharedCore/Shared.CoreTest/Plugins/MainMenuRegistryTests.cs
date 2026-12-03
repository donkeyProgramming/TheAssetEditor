using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Events;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

namespace Shared.CoreTest.Plugins
{
    public class MainMenuRegistryTests
    {
        class FirstCommand : IAeCommand
        {
            public int Runs { get; private set; }
            public int OtherRuns { get; private set; }
            public void Execute() => Runs++;
            public void Other() => OtherRuns++;
        }

        class SecondCommand : IAeCommand
        {
            public void Execute() { }
        }

        class TestCommandFactory(IServiceProvider provider) : IUiCommandFactory
        {
            public T Create<T>(Action<T>? configure = null) where T : IAeCommand => provider.GetRequiredService<T>();
            public CommandBuilder<T> CreateWithBuilder<T>() where T : IAeUndoCommandCommand => throw new NotSupportedException();
        }

        static MainMenuRegistry Build(Action<IPluginRegistrar> register, out ServiceProvider provider, Action<IServiceCollection>? configure = null)
        {
            var services = new ServiceCollection();
            services.AddSingleton<MainMenuRegistry>();
            configure?.Invoke(services);
            register(new PluginRegistrar(services, "test"));
            provider = services.BuildServiceProvider();
            return provider.GetRequiredService<MainMenuRegistry>();
        }

        [Test]
        public void Items_keep_their_registration_order_per_menu()
        {
            var registry = Build(r =>
            {
                r.AddMenuItem<FirstCommand>(MainMenu.Reports, "Key.B");
                r.AddMenuItem<SecondCommand>(MainMenu.File, "Key.File");
                r.AddMenuItem<SecondCommand>(MainMenu.Reports, "Key.A", group: "Search");
            }, out _);

            Assert.That(registry.Menus, Is.EqualTo(new[] { MainMenu.Reports, MainMenu.File }));
            Assert.That(registry.Get(MainMenu.Reports).Select(x => x.LanguageKey), Is.EqualTo(new[] { "Key.B", "Key.A" }));
            Assert.That(registry.Get(MainMenu.Reports).Select(x => x.Group), Is.EqualTo(new[] { "", "Search" }));
            Assert.That(registry.Get(MainMenu.Help), Is.Empty);
        }

        [Test]
        public void An_item_runs_its_command_through_the_factory()
        {
            var registry = Build(r =>
            {
                r.AddMenuItem<FirstCommand>(MainMenu.File, "Key.Execute");
                r.AddMenuItem<FirstCommand>(MainMenu.File, "Key.Other", x => x.Other());
            }, out var provider, services => services.AddSingleton<FirstCommand>());
            var factory = new TestCommandFactory(provider);

            foreach (var item in registry.Get(MainMenu.File))
                item.Execute(factory);

            var command = provider.GetRequiredService<FirstCommand>();
            Assert.That(command.Runs, Is.EqualTo(1));
            Assert.That(command.OtherRuns, Is.EqualTo(1));
        }

        [Test]
        public void The_command_is_registered_as_transient_unless_already_registered()
        {
            var services = new ServiceCollection();
            services.AddSingleton<FirstCommand>();
            var registrar = new PluginRegistrar(services, "test");

            registrar.AddMenuItem<FirstCommand>(MainMenu.File, "Key.First");
            registrar.AddMenuItem<SecondCommand>(MainMenu.File, "Key.Second");
            registrar.AddMenuItem<SecondCommand>(MainMenu.File, "Key.SecondAgain");

            Assert.That(services.Single(x => x.ServiceType == typeof(FirstCommand)).Lifetime, Is.EqualTo(ServiceLifetime.Singleton));
            Assert.That(services.Single(x => x.ServiceType == typeof(SecondCommand)).Lifetime, Is.EqualTo(ServiceLifetime.Transient));
        }

        [TestCase("", "Key")]
        [TestCase("File", " ")]
        public void A_missing_menu_or_key_is_refused(string menu, string key)
        {
            var registrar = new PluginRegistrar(new ServiceCollection(), "test");
            Assert.Throws<ArgumentException>(() => registrar.AddMenuItem<FirstCommand>(menu, key));
        }
    }
}
