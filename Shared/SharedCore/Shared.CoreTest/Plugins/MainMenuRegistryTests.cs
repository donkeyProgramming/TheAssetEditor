using System.Windows.Input;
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

        [Test]
        public void A_shortcut_is_parsed_when_the_item_is_added()
        {
            var registry = Build(r =>
            {
                r.AddMenuItem<FirstCommand>(MainMenu.File, "Key.With", shortcut: "Ctrl+Shift+H");
                r.AddMenuItem<SecondCommand>(MainMenu.File, "Key.Without");
            }, out _);

            var items = registry.Get(MainMenu.File);
            Assert.That(items[0].Shortcut!.Key, Is.EqualTo(Key.H));
            Assert.That(items[0].Shortcut!.Modifiers, Is.EqualTo(ModifierKeys.Control | ModifierKeys.Shift));
            Assert.That(registry.GetShortcut(items[0]), Is.SameAs(items[0].Shortcut));
            Assert.That(MainMenuShortcuts.Text(items[0].Shortcut!), Is.EqualTo("Ctrl+Shift+H"));
            Assert.That(items[1].Shortcut, Is.Null);
            Assert.That(registry.GetShortcut(items[1]), Is.Null);
        }

        // A letter on its own can't be a WPF key binding, and gibberish isn't a key
        [TestCase("H")]
        [TestCase("Ctrl+Nonsense")]
        public void A_shortcut_wpf_cant_bind_is_refused_and_named(string shortcut)
        {
            var registrar = new PluginRegistrar(new ServiceCollection(), "test");
            var e = Assert.Throws<ArgumentException>(() => registrar.AddMenuItem<FirstCommand>(MainMenu.File, "Key", shortcut: shortcut));
            Assert.That(e!.Message, Does.Contain(shortcut));
        }

        [Test]
        public void The_first_item_with_a_key_gets_it_and_core_keys_are_never_given_out()
        {
            var registry = Build(r =>
            {
                r.AddMenuItem<FirstCommand>(MainMenu.File, "Key.First", shortcut: "F6");
                r.AddMenuItem<SecondCommand>(MainMenu.Reports, "Key.Second", shortcut: "F6");
                r.AddMenuItem<SecondCommand>(MainMenu.Reports, "Key.Search", shortcut: "Ctrl+Shift+F");
            }, out _);

            var first = registry.Get(MainMenu.File).Single();
            var (second, search) = (registry.Get(MainMenu.Reports)[0], registry.Get(MainMenu.Reports)[1]);
            Assert.That(registry.GetShortcut(first)?.Key, Is.EqualTo(Key.F6));
            Assert.That(registry.GetShortcut(second), Is.Null);
            Assert.That(registry.GetShortcut(search), Is.Null);

            var reasons = MainMenuShortcuts.Resolve([first, second, search]);
            Assert.That(reasons[first], Is.Null);
            Assert.That(reasons[second], Does.Contain("Key.First"));
            Assert.That(reasons[search], Does.Contain("AssetEditor uses itself"));
        }
    }
}
