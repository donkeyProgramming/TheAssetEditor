using System.Diagnostics;
using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.Services;

namespace E2EVerification
{
    // The Reports menu and File > New AnimPack come from the plugins' menu registrations, in the order the plugins load:
    // the Animation Pack Editor's META JSON report, the audio library's dialogue event reports, then Game File Reports'.
    public class MainMenuItemsTests
    {
        [Test]
        public void Reports_and_file_menus_keep_their_items_and_order()
        {
            using var runner = new AppTestRunner();
            var localization = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localization.LoadLanguage("en");
            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();

            var reports = menuBar.GetPluginMenuItems(MainMenu.Reports).Select(x => x.IsSeparator ? "-" : x.Header);
            Assert.That(reports, Is.EqualTo(new[]
            {
                "Meta Jsons", "-",
                "Dialogue Events with State Groups", "Dialogue Event and Event Names", "-",
                "Rmv2", "Bmd Report", "Meta Data", "File List", "Materials", "Dat Dump", "Game Packs", "-", "Search",
            }));

            var file = menuBar.GetPluginMenuItems(MainMenu.File).Select(x => x.Header);
            Assert.That(file, Does.Contain(localization.Get("MenuBar.File.NewAnimPackWh3")));
            Assert.That(file, Does.Contain(localization.Get("MenuBar.File.NewAnimPack3K")));
            Assert.That(file, Does.Contain(localization.Get("DawnOfWar4Reference.Add")));
            Assert.That(file, Does.Contain(localization.Get("DawnOfWar4Reference.Refresh")));
            Assert.That(file, Does.Contain(localization.Get("DawnOfWar4Reference.Remove")));
            Assert.That(menuBar.GetPluginOnlyMenus(), Is.Empty);
        }

        [TestCase("en")]
        [TestCase("cn")]
        [TestCase("fr")]
        public void A_plugin_can_supply_a_localised_tooltip_alongside_its_menu_label(string language)
        {
            using var runner = new AppTestRunner();
            var localisation = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localisation.LoadLanguage(language);
            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();

            var reports = menuBar.GetPluginMenuItems(MainMenu.Reports);
            var header = localisation.Get("MenuBar.Reports.Search");
            var search = reports.Single(item => item.Header == header);
            Assert.That(search.ToolTip, Is.EqualTo(localisation.Get("MenuBar.Reports.Search.ToolTip")));
            Assert.That(reports.Where(item => item.IsSeparator).Select(item => item.ToolTip), Is.All.Null);
        }

        [Test]
        public void Shared_menu_tooltips_are_optional()
        {
            using var runner = new AppTestRunner();
            var localisation = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localisation.LoadLanguage("en");

            Assert.That(localisation.GetToolTip("MenuBar.File.OpenFile"), Is.EqualTo("Open a file from the loaded packs."));
            Assert.That(localisation.GetToolTip("MenuBar.File.SaveAll"), Is.EqualTo("Save changes in all editors and packs."));
            Assert.That(localisation.GetToolTip("MenuBar.UnknownItem"), Is.Null);
        }

        [Test]
        public void An_item_a_plugin_adds_to_Edit_doesnt_make_a_second_Edit_menu()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            MainMenuItemRegistration Item(string menu) =>
                new() { Menu = menu, Group = "", LanguageKey = $"{menu} item", CommandType = typeof(IAeCommand), Execute = _ => { } };
            var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, new MainMenuRegistry([Item(MainMenu.Edit), Item("Mine")]));

            var editItem = menuBar.GetPluginMenuItems(MainMenu.Edit).Single();
            Assert.That(editItem.Header, Is.EqualTo("Edit item"));
            Assert.That(editItem.Command, Is.Not.Null);
            Assert.That(editItem.ToolTip, Is.Null);
            Assert.That(menuBar.GetPluginMenuItems("Mine").Single().ToolTip, Is.Null);
            Assert.That(menuBar.GetPluginOnlyMenus().Select(x => x.Menu), Is.EqualTo(new[] { "Mine" }));
        }

        // Built-in plugins mustn't take each other's keys, or core's
        [Test]
        public void Every_shortcut_a_built_in_plugin_asks_for_it_gets()
        {
            using var runner = new AppTestRunner();
            var registry = runner.ServiceProvider.GetRequiredService<MainMenuRegistry>();

            var reasons = MainMenuShortcuts.Resolve(registry.Menus.SelectMany(registry.Get));
            Assert.That(reasons.Values.OfType<string>(), Is.Empty);
        }

        [TestCase("en")]
        [TestCase("cn")]
        [TestCase("fr")]
        public void Open_game_packs_lists_registered_games_with_localised_labels(string language)
        {
            using var runner = new AppTestRunner();
            var localisation = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localisation.LoadLanguage(language);
            using var scope = runner.ServiceProvider.CreateScope();
            var menu = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();
            var items = menu.SupportedGames;

            Assert.That(items.Select(item => item.Game), Is.EqualTo(GameInformationDatabase.GetSelectableGames(Debugger.IsAttached).Select(game => game.Game)));
            foreach (var item in items)
            {
                var labelKey = $"MenuBar.File.Game{item.Game}";
                var label = localisation.Get(labelKey);
                Assert.That(label, Is.Not.EqualTo(labelKey));
                Assert.That(item.Header, Is.EqualTo(label));
                Assert.That(item.Command.CanExecute(item.Game), Is.True);
            }
        }

        [TestCase("en")]
        [TestCase("cn")]
        [TestCase("fr")]
        public void Every_menu_item_has_text_in_the_language_files(string language)
        {
            using var runner = new AppTestRunner();
            var localization = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localization.LoadLanguage(language);
            var items = runner.ServiceProvider.GetRequiredService<MainMenuRegistry>().Menus
                .SelectMany(runner.ServiceProvider.GetRequiredService<MainMenuRegistry>().Get)
                .ToList();
            Assert.That(items, Has.Count.GreaterThan(10));

            var missing = items.Select(x => x.LanguageKey).Where(key => localization.Get(key) == key).ToList();
            Assert.That(missing, Is.Empty);
        }
    }
}
