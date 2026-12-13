using System.Diagnostics;
using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Games;
using Shared.Core.Settings;

namespace E2EVerification
{
    // ION is still being worked on, so it is only offered while a debugger is attached
    public class DebugOnlyGameTests
    {
        [Test]
        public void Only_ION_needs_a_debugger()
        {
            var normal = GameInformationDatabase.GetSelectableGames(isDebugging: false).Select(x => x.Game);
            var debugging = GameInformationDatabase.GetSelectableGames(isDebugging: true).Select(x => x.Game);

            Assert.That(debugging, Is.EqualTo(GameInformationDatabase.Games.Keys));
            Assert.That(debugging.Except(normal), Is.EqualTo(new[] { Game.FruitOfTheDragon }));
        }

        [Test]
        public void The_settings_window_hides_it_but_keeps_its_folder_on_save()
        {
            if (Debugger.IsAttached)
                Assert.Ignore("The game is listed while a debugger is attached");

            using var runner = new AppTestRunner();
            var service = runner.ServiceProvider.GetRequiredService<ApplicationSettingsService>();
            Assert.That(service.AllowSettingsUpdate, Is.False, "This test must not write the real settings file");
            var directories = service.CurrentSettings.GameDirectories;
            directories.Clear();
            directories.Add(new(Game.FruitOfTheDragon, @"c:\ion"));
            directories.Add(new(Game.Warhammer3, @"c:\old"));

            using var scope = runner.ServiceProvider.CreateScope();
            var viewModel = scope.ServiceProvider.GetRequiredService<SettingsViewModel>();
            Assert.That(viewModel.Games, Does.Contain(Game.Warhammer3).And.Not.Contain(Game.FruitOfTheDragon));
            Assert.That(viewModel.GameDirectores.Select(x => x.Game), Is.EquivalentTo(viewModel.Games));

            viewModel.GameDirectores.Single(x => x.Game == Game.Warhammer3).Path = @"c:\new";
            viewModel.SaveCommand.Execute(null);

            Assert.That(directories.Single(x => x.Game == Game.FruitOfTheDragon).Path, Is.EqualTo(@"c:\ion"));
            Assert.That(directories.Single(x => x.Game == Game.Warhammer3).Path, Is.EqualTo(@"c:\new"));
        }
    }
}
