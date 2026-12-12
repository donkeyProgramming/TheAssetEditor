using System.Windows;
using System.Windows.Controls;
using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Settings;
using Shared.Core.ToolCreation;

namespace E2EVerification
{
    // The side panels below the pack tree: which show, what the View menu's checkboxes change, and the space they take
    public class PluginPanelsTests
    {
        class PanelViewModel { }

        static PanelRegistration Panel(string id, Type? viewModel = null) =>
            new() { Id = id, LanguageKey = "MenuBar.View", ViewModelType = viewModel ?? typeof(PanelViewModel), ViewType = typeof(TextBlock) };

        static MainViewModel Create(AppTestRunner runner, params PanelRegistration[] panels)
        {
            var scope = runner.ServiceProvider.CreateScope();
            return ActivatorUtilities.CreateInstance<MainViewModel>(scope.ServiceProvider, new PanelRegistry(panels));
        }

        [Test]
        public void Panels_show_unless_the_user_hid_them()
        {
            using var runner = new AppTestRunner();
            runner.ServiceProvider.GetRequiredService<ApplicationSettingsService>().CurrentSettings.HiddenPanels.Add("hidden");

            var main = Create(runner, Panel("shown"), Panel("hidden"));

            Assert.That(main.Panels.Select(x => (x.Id, x.IsVisible)), Is.EqualTo(new[] { ("shown", true), ("hidden", false) }));
            Assert.That(main.VisiblePanels.Select(x => x.Id), Is.EqualTo(new[] { "shown" }));
            Assert.That(main.SelectedPanel?.Id, Is.EqualTo("shown"));
            Assert.That(main.HasVisiblePanels, Is.True);
            Assert.That(main.PanelAreaHeight.IsStar, Is.True);
        }

        [Test]
        public void Without_panels_the_tree_has_the_column()
        {
            using var runner = new AppTestRunner();

            var main = Create(runner);

            Assert.That(main.Panels, Is.Empty);
            Assert.That(main.HasVisiblePanels, Is.False);
            Assert.That(main.PanelAreaHeight, Is.EqualTo(new GridLength(0)));
        }

        [Test]
        public void Hiding_and_showing_a_panel_is_remembered_and_keeps_the_users_size()
        {
            using var runner = new AppTestRunner();
            var settings = runner.ServiceProvider.GetRequiredService<ApplicationSettingsService>().CurrentSettings;
            var main = Create(runner, Panel("a"), Panel("b"));
            main.PanelAreaHeight = new GridLength(2, GridUnitType.Star);   // as the splitter would

            main.Panels[0].IsVisible = false;
            Assert.That(settings.HiddenPanels, Is.EqualTo(new[] { "a" }));
            Assert.That(main.VisiblePanels.Select(x => x.Id), Is.EqualTo(new[] { "b" }));
            Assert.That(main.SelectedPanel?.Id, Is.EqualTo("b"));

            main.Panels[1].IsVisible = false;
            Assert.That(settings.HiddenPanels, Is.EqualTo(new[] { "a", "b" }));
            Assert.That(main.HasVisiblePanels, Is.False);
            Assert.That(main.PanelAreaHeight, Is.EqualTo(new GridLength(0)));

            main.Panels[0].IsVisible = true;
            Assert.That(settings.HiddenPanels, Is.EqualTo(new[] { "b" }));
            Assert.That(main.SelectedPanel?.Id, Is.EqualTo("a"), "a panel the user just showed is the one in front");
            Assert.That(main.PanelAreaHeight, Is.EqualTo(new GridLength(2, GridUnitType.Star)));
        }

        [Test, Apartment(ApartmentState.STA)]
        public void A_panels_view_gets_its_view_model_and_a_broken_one_says_so()
        {
            using var runner = new AppTestRunner();
            var main = Create(runner, Panel("missing-view-model"), Panel("working", typeof(ApplicationSettingsService)));

            var working = main.Panels[1].View;
            Assert.That(working, Is.InstanceOf<TextBlock>());
            Assert.That(working.DataContext, Is.SameAs(runner.ServiceProvider.GetRequiredService<ApplicationSettingsService>()));

            var view = main.Panels[0].View;

            Assert.That(view, Is.InstanceOf<TextBlock>());
            Assert.That(((TextBlock)view).Text, Does.Contain(nameof(PanelViewModel)), "PanelViewModel isn't registered, so the panel says that instead of throwing");
            Assert.That(main.Panels[0].View, Is.SameAs(view), "the view is created once");
        }
    }
}
