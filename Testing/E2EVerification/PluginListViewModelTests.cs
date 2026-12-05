using AssetEditor.ViewModels;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace E2EVerification
{
    // Settings > Plugins: the checkboxes write ApplicationSettings.DisabledPlugins, which the host reads at the next start
    public class PluginListViewModelTests
    {
        // Bundled inside the exe, like Editors.Shared.Core's plugin: no folder
        static readonly PluginRecord s_builtIn = new("shared-editors", "Shared editors", "0.79.0", null, PluginSource.BuiltIn, null, PluginStatus.Loaded);
        // Shipped in the install's Plugins folder
        static readonly PluginRecord s_shipped = new("kitbash", "Kitbash", "0.79.0", null, PluginSource.BuiltIn, @"C:\Program Files\AssetEditor\Plugins\kitbash", PluginStatus.Loaded);
        static readonly PluginRecord s_hello = new("hello", "Hello Editor", "1.0.0", "0.79.0", PluginSource.Folder, @"C:\Users\me\AssetEditor\Plugins\Hello", PluginStatus.Loaded);
        static readonly PluginRecord s_other = new("other", "Other", "2.0.0", "0.78.0", PluginSource.Folder, @"C:\dev\Other", PluginStatus.Disabled, "Turned off in Settings");

        static LocalizationManager English()
        {
            var localization = new LocalizationManager();
            localization.LoadLanguage("en");
            return localization;
        }

        static PluginListViewModel Create(ApplicationSettings settings, params PluginRecord[] plugins) =>
            new(new PluginCatalog(plugins), settings, English());

        [Test]
        public void Unticking_a_folder_plugin_disables_it_and_the_save_keeps_it()
        {
            var service = new ApplicationSettingsService();
            var list = Create(service.CurrentSettings, s_builtIn, s_hello);

            list.Plugins.Single(x => x.Id == "hello").IsEnabled = false;
            list.ApplyTo(service.CurrentSettings);

            var reloaded = new ApplicationSettingsService();
            reloaded.LoadFromJson(service.ToJson());
            Assert.That(reloaded.CurrentSettings.DisabledPlugins, Is.EqualTo(new[] { "hello" }));
        }

        [Test]
        public void Ticking_a_disabled_plugin_enables_it_and_keeps_ids_of_plugins_not_listed()
        {
            var settings = new ApplicationSettings { DisabledPlugins = ["other", "gone"] };
            var list = Create(settings, s_builtIn, s_hello, s_other);

            var other = list.Plugins.Single(x => x.Id == "other");
            Assert.That(other.IsEnabled, Is.False);

            other.IsEnabled = true;
            list.ApplyTo(settings);

            Assert.That(settings.DisabledPlugins, Is.EqualTo(new[] { "gone" }));
        }

        [Test]
        public void Plugins_bundled_in_the_exe_are_on_and_cant_be_turned_off()
        {
            var settings = new ApplicationSettings { DisabledPlugins = ["shared-editors"] };
            var list = Create(settings, s_builtIn);
            var shared = list.Plugins.Single();

            Assert.That(shared.IsEnabled, Is.True);
            Assert.That(shared.CanToggle, Is.False);
            Assert.Throws<InvalidOperationException>(() => shared.IsEnabled = false);

            // An id a bundled plugin has in the list (edited by hand) is left alone, not added or dropped
            list.ApplyTo(settings);
            Assert.That(settings.DisabledPlugins, Is.EqualTo(new[] { "shared-editors" }));
        }

        [Test]
        public void Unticking_a_shipped_built_in_plugin_disables_it_and_the_save_keeps_it()
        {
            var service = new ApplicationSettingsService();
            var list = Create(service.CurrentSettings, s_builtIn, s_shipped);
            var kitbash = list.Plugins.Single(x => x.Id == "kitbash");
            Assert.That(kitbash.CanToggle, Is.True);
            Assert.That(kitbash.IsEnabled, Is.True);

            kitbash.IsEnabled = false;
            Assert.That(list.HasChanges, Is.True);
            list.ApplyTo(service.CurrentSettings);

            var reloaded = new ApplicationSettingsService();
            reloaded.LoadFromJson(service.ToJson());
            Assert.That(reloaded.CurrentSettings.DisabledPlugins, Is.EqualTo(new[] { "kitbash" }));
        }

        [Test]
        public void A_shipped_built_in_plugin_turned_off_starts_unticked_and_ticking_it_enables_it()
        {
            var settings = new ApplicationSettings { DisabledPlugins = ["kitbash"] };
            var list = Create(settings, s_builtIn, s_shipped with { Status = PluginStatus.Disabled, Message = "Turned off in Settings > Plugins" });

            var kitbash = list.Plugins.Single(x => x.Id == "kitbash");
            Assert.That(kitbash.IsEnabled, Is.False);

            kitbash.IsEnabled = true;
            list.ApplyTo(settings);
            Assert.That(settings.DisabledPlugins, Is.Empty);
        }

        [Test]
        public void The_restart_line_shows_only_while_something_differs_from_startup()
        {
            var list = Create(new ApplicationSettings(), s_builtIn, s_hello);
            var hello = list.Plugins.Single(x => x.Id == "hello");
            Assert.That(list.HasChanges, Is.False);

            hello.IsEnabled = false;
            Assert.That(list.HasChanges, Is.True);

            hello.IsEnabled = true;
            Assert.That(list.HasChanges, Is.False);
        }

        [Test]
        public void Rows_show_the_record()
        {
            var failed = s_other with { Status = PluginStatus.Failed, Message = "Register threw", Warnings = ["Replaces IPackFileService"] };
            var list = Create(new ApplicationSettings(), s_builtIn, failed);

            var builtIn = list.Plugins[0];
            Assert.That(builtIn.Source, Is.EqualTo("Built-in"));
            Assert.That(builtIn.BuiltForVersion, Is.Empty);
            Assert.That(builtIn.Status, Is.EqualTo("Loaded"));
            Assert.That(builtIn.Details, Is.Null);
            Assert.That(builtIn.SourceToolTip, Is.Null);

            var row = list.Plugins[1];
            Assert.That(row.Version, Is.EqualTo("2.0.0"));
            Assert.That(row.BuiltForVersion, Is.EqualTo("0.78.0"));
            Assert.That(row.Source, Is.EqualTo(@"C:\dev\Other"));
            Assert.That(row.SourceToolTip, Is.EqualTo(@"C:\dev\Other"));
            Assert.That(row.Status, Is.EqualTo("Failed"));
            Assert.That(row.Details, Is.EqualTo("Register threw" + Environment.NewLine + "Replaces IPackFileService"));

            var hello = Create(new ApplicationSettings(), s_hello).Plugins.Single();
            Assert.That(hello.Source, Is.EqualTo(@"…\Plugins\Hello"));

            // A shipped built-in says Built-in, with its folder as the tooltip
            var shipped = Create(new ApplicationSettings(), s_shipped).Plugins.Single();
            Assert.That(shipped.Source, Is.EqualTo("Built-in"));
            Assert.That(shipped.SourceToolTip, Is.EqualTo(s_shipped.Folder));
        }

        [Test]
        public void Two_folder_plugins_with_one_id_share_their_checkbox()
        {
            var duplicate = s_hello with { Folder = @"C:\dev\Hello", Status = PluginStatus.Failed };
            var settings = new ApplicationSettings();
            var list = Create(settings, s_hello, duplicate);

            list.Plugins[0].IsEnabled = false;
            list.ApplyTo(settings);

            Assert.That(list.Plugins[1].IsEnabled, Is.False);
            Assert.That(settings.DisabledPlugins, Is.EqualTo(new[] { "hello" }));
        }

        [Test]
        public void Without_a_catalog_the_list_is_empty()
        {
            var list = new PluginListViewModel(null, new ApplicationSettings(), English());

            Assert.That(list.Plugins, Is.Empty);
        }
    }
}
