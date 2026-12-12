using System.Windows.Controls;
using AssetEditor.ViewModels;
using Shared.Core.Plugins;
using Shared.Core.Settings;

namespace E2EVerification
{
    [Apartment(ApartmentState.STA)]
    public class PluginSettingsPageTests
    {
        public class PageSettings
        {
            public int Count { get; set; } = 1;
        }

        public class PageView : UserControl;

        public class BrokenView : UserControl
        {
            public BrokenView() => throw new InvalidOperationException("broken on purpose");
        }

        static ApplicationSettingsService Load(string json)
        {
            var service = new ApplicationSettingsService();
            service.LoadFromJson(json);
            return service;
        }

        [Test]
        public void The_page_shows_the_plugins_view_on_a_copy_that_Save_applies()
        {
            var service = Load("""{ "Plugins": { "page": { "Count": 4 } } }""");
            var page = new PluginSettingsPageViewModel(new PluginSettingsPageRegistration("page", typeof(PageSettings), typeof(PageView)), "Page", service);

            var view = (PageView)page.View;
            var copy = (PageSettings)view.DataContext;
            Assert.That(page.View, Is.SameAs(view), "The view is made once");
            Assert.That(copy.Count, Is.EqualTo(4));

            copy.Count = 5;
            Assert.That(service.GetPluginSettings<PageSettings>("page").Count, Is.EqualTo(4));
            Assert.That(page.Apply(service), Is.True);
            Assert.That(service.GetPluginSettings<PageSettings>("page").Count, Is.EqualTo(5));
        }

        [Test]
        public void A_view_that_cant_be_made_shows_why()
        {
            var page = new PluginSettingsPageViewModel(new PluginSettingsPageRegistration("page", typeof(PageSettings), typeof(BrokenView)), "Page", Load("{}"));

            var view = page.View;

            Assert.That(view, Is.TypeOf<TextBlock>());
            Assert.That(((TextBlock)view).Text, Does.Contain("broken on purpose"));
        }
    }
}
