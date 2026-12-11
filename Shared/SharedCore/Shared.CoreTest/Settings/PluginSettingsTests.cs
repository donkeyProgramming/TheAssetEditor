using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.Settings;

namespace Shared.CoreTest.Settings
{
    public class PluginSettingsTests
    {
        public class HelloSettings
        {
            public int Count { get; set; } = 1;
            public string Name { get; set; } = "default";
        }

        public class MigratingSettings : IMigratesRetiredSettings
        {
            public int OldValue { get; set; }

            public void Migrate(RetiredSettingsFields retired)
            {
                if (retired.TryTake<int>("OldValue", out var value))
                    OldValue = value;
            }
        }

        static ApplicationSettingsService Load(string json)
        {
            var service = new ApplicationSettingsService();
            service.LoadFromJson(json);
            return service;
        }

        static JsonNode Saved(ApplicationSettingsService service) => JsonNode.Parse(service.ToJson())!;

        [Test]
        public void A_plugin_reads_its_section_and_its_changes_are_saved()
        {
            var service = Load("""{ "Plugins": { "hello": { "Count": 5, "Name": "kept" } } }""");

            var settings = service.GetPluginSettings<HelloSettings>("hello");
            Assert.That(settings.Count, Is.EqualTo(5));
            Assert.That(settings.Name, Is.EqualTo("kept"));
            Assert.That(service.GetPluginSettings<HelloSettings>("hello"), Is.SameAs(settings));

            settings.Count = 6;
            Assert.That(Saved(service)["Plugins"]!["hello"]!["Count"]!.GetValue<int>(), Is.EqualTo(6));
        }

        [Test]
        public void A_plugin_with_no_section_gets_the_defaults_and_they_are_saved()
        {
            var service = Load("{}");

            var settings = service.GetPluginSettings<HelloSettings>("hello");

            Assert.That(settings.Count, Is.EqualTo(1));
            Assert.That(Saved(service)["Plugins"]!["hello"]!["Name"]!.GetValue<string>(), Is.EqualTo("default"));
        }

        [Test]
        public void Sections_and_fields_nothing_reads_survive_a_save()
        {
            var service = Load("""{ "Plugins": { "not-loaded": { "Anything": [1, 2] } }, "FromANewerVersion": "x" }""");
            service.GetPluginSettings<HelloSettings>("hello");

            var saved = Saved(service);

            Assert.That(saved["Plugins"]!["not-loaded"]!["Anything"]![1]!.GetValue<int>(), Is.EqualTo(2));
            Assert.That(saved["FromANewerVersion"]!.GetValue<string>(), Is.EqualTo("x"));
        }

        [Test]
        public void A_section_that_doesnt_read_is_left_as_it_is_on_save()
        {
            var service = Load("""{ "Plugins": { "hello": { "Count": "not a number" } } }""");

            var settings = service.GetPluginSettings<HelloSettings>("hello");
            settings.Count = 7;

            Assert.That(settings.Name, Is.EqualTo("default"));
            Assert.That(Saved(service)["Plugins"]!["hello"]!["Count"]!.GetValue<string>(), Is.EqualTo("not a number"));
        }

        [Test]
        public void Loading_again_hands_out_new_objects()
        {
            var service = Load("""{ "Plugins": { "hello": { "Count": 2 } } }""");
            var first = service.GetPluginSettings<HelloSettings>("hello");

            service.LoadFromJson("""{ "Plugins": { "hello": { "Count": 3 } } }""");

            Assert.That(service.GetPluginSettings<HelloSettings>("hello"), Is.Not.SameAs(first));
            Assert.That(service.GetPluginSettings<HelloSettings>("hello").Count, Is.EqualTo(3));
        }

        [Test]
        public void A_retired_field_is_migrated_once_and_then_dropped()
        {
            var service = Load("""{ "OldValue": 42 }""");

            var settings = service.GetPluginSettings<MigratingSettings>("migrating");
            var saved = Saved(service);

            Assert.That(settings.OldValue, Is.EqualTo(42));
            Assert.That(saved["OldValue"], Is.Null);
            Assert.That(saved["Plugins"]!["migrating"]!["OldValue"]!.GetValue<int>(), Is.EqualTo(42));
        }

        [Test]
        public void An_existing_section_is_not_migrated_again()
        {
            var service = Load("""{ "OldValue": 42, "Plugins": { "migrating": { "OldValue": 1 } } }""");

            Assert.That(service.GetPluginSettings<MigratingSettings>("migrating").OldValue, Is.EqualTo(1));
        }

        [Test]
        public void AddSettings_makes_the_section_injectable()
        {
            var services = new ServiceCollection();
            var settingsService = Load("""{ "Plugins": { "hello": { "Count": 9 } } }""");
            services.AddSingleton(settingsService);
            new PluginRegistrar(services, "hello").AddSettings<HelloSettings>();

            using var provider = services.BuildServiceProvider();

            Assert.That(provider.GetRequiredService<HelloSettings>().Count, Is.EqualTo(9));
            Assert.That(provider.GetRequiredService<HelloSettings>(), Is.SameAs(settingsService.GetPluginSettings<HelloSettings>("hello")));
        }

        [Test]
        public void A_plugin_has_one_settings_type()
        {
            var registrar = new PluginRegistrar(new ServiceCollection(), "hello");
            registrar.AddSettings<HelloSettings>();

            Assert.Throws<InvalidOperationException>(() => registrar.AddSettings<MigratingSettings>());
        }

        [Test]
        public void AddSettings_with_a_view_registers_a_settings_page()
        {
            var services = new ServiceCollection();
            var registrar = new PluginRegistrar(services, "hello");
            registrar.AddSettings<HelloSettings, object>();

            Assert.That(registrar.SettingsPage, Is.EqualTo(new PluginSettingsPageRegistration("hello", typeof(HelloSettings), typeof(object))));
            Assert.That(services.Count(x => x.ServiceType == typeof(PluginSettingsPageRegistration)), Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => registrar.AddSettings<MigratingSettings, object>());
        }

        [Test]
        public void A_settings_copy_changes_the_live_settings_only_when_applied()
        {
            var service = Load("""{ "Plugins": { "hello": { "Count": 5, "Name": "kept" } } }""");
            var live = service.GetPluginSettings<HelloSettings>("hello");

            var copy = (HelloSettings)service.CreatePluginSettingsCopy("hello", typeof(HelloSettings));
            copy.Count = 8;
            Assert.That(copy, Is.Not.SameAs(live));
            Assert.That(live.Count, Is.EqualTo(5));

            Assert.That(service.ApplyPluginSettings("hello", copy), Is.True);
            Assert.That(live.Count, Is.EqualTo(8));
            Assert.That(live.Name, Is.EqualTo("kept"));
            Assert.That(service.GetPluginSettings<HelloSettings>("hello"), Is.SameAs(live));
            Assert.That(Saved(service)["Plugins"]!["hello"]!["Count"]!.GetValue<int>(), Is.EqualTo(8));
        }

        [Test]
        public void Applying_an_unchanged_copy_leaves_an_unreadable_section_as_it_is()
        {
            var service = Load("""{ "Plugins": { "hello": { "Count": "not a number" } } }""");

            var copy = service.CreatePluginSettingsCopy("hello", typeof(HelloSettings));

            Assert.That(service.ApplyPluginSettings("hello", copy), Is.False);
            Assert.That(Saved(service)["Plugins"]!["hello"]!["Count"]!.GetValue<string>(), Is.EqualTo("not a number"));
        }

        [Test]
        public void Applying_a_changed_copy_replaces_an_unreadable_section()
        {
            var service = Load("""{ "Plugins": { "hello": { "Count": "not a number" } } }""");

            var copy = (HelloSettings)service.CreatePluginSettingsCopy("hello", typeof(HelloSettings));
            copy.Count = 3;

            Assert.That(service.ApplyPluginSettings("hello", copy), Is.True);
            Assert.That(Saved(service)["Plugins"]!["hello"]!["Count"]!.GetValue<int>(), Is.EqualTo(3));
        }
    }
}
