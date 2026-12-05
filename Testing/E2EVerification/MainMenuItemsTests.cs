using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    // The Reports menu and File > New AnimPack come from the plugins' menu registrations, in the order the plugins load:
    // the Animation Pack Editor's META JSON report, the audio library's dialogue event reports, then Game File Reports'.
    [Apartment(ApartmentState.STA)]
    public class MainMenuItemsTests
    {
        [Test]
        public void Reports_and_file_menus_keep_their_items_and_order()
        {
            using var runner = new AssetEditorTestRunner();
            var localization = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localization.LoadLanguage("en");
            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();

            var reports = menuBar.GetPluginMenuItems(MainMenu.Reports).Select(x => x.IsSeparator ? "-" : x.Header);
            Assert.That(reports, Is.EqualTo(new[]
            {
                "Meta Jsons", "-",
                "Dialogue Events with State Groups", "Dialogue Event and Event Names", "-",
                "Rmv2", "Bmd Report", "Meta Data", "File List", "Materials", "Dat Dump", "-", "Search",
            }));

            var file = menuBar.GetPluginMenuItems(MainMenu.File).Select(x => x.Header);
            Assert.That(file, Is.EqualTo(new[] { localization.Get("MenuBar.File.NewAnimPackWh3"), localization.Get("MenuBar.File.NewAnimPack3K") }));
            Assert.That(menuBar.GetPluginOnlyMenus(), Is.Empty);
        }

        [TestCase("en")]
        [TestCase("cn")]
        [TestCase("fr")]
        public void Every_menu_item_has_text_in_the_language_files(string language)
        {
            using var runner = new AssetEditorTestRunner();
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
