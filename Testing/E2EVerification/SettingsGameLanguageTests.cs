using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Games;
using Shared.Core.Services;
using Shared.Core.Settings;

namespace E2EVerification
{
    public class SettingsGameLanguageTests
    {
        [Test]
        public void The_list_follows_the_active_game()
        {
            using var runner = new AppTestRunner();
            var settings = runner.ServiceProvider.GetRequiredService<ApplicationSettingsService>().CurrentSettings;
            settings.ActiveGame = Game.Warhammer3;
            settings.GameLanguage = GameLanguage.Korean;
            using var scope = runner.ServiceProvider.CreateScope();
            var viewModel = scope.ServiceProvider.GetRequiredService<SettingsViewModel>();

            Assert.That(viewModel.GameLanguage, Is.EqualTo(GameLanguage.Korean));
            Assert.That(viewModel.GameLanguages.Select(x => x.Language), Does.Contain(GameLanguage.Korean));

            viewModel.ActiveGame = Game.Rome2;

            Assert.That(viewModel.GameLanguage, Is.EqualTo(GameLanguage.SameAsGame));
            Assert.That(viewModel.GameLanguages.Select(x => x.Language), Does.Contain(GameLanguage.French).And.Not.Contain(GameLanguage.Korean));
        }

        [Test]
        public void Every_language_has_a_name()
        {
            using var runner = new AppTestRunner();
            var localization = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localization.LoadLanguage("en");

            var keys = Enum.GetValues<GameLanguage>().Select(x => $"SettingsWindow.GameLanguage.{x}");
            Assert.That(keys.Where(key => localization.Get(key) == key), Is.Empty);
        }
    }
}
