using System.Windows;
using System.Windows.Data;
using Shared.Ui.Common.DataTemplates;

namespace Shared.UiTest.Common
{
    // Editor XAML looks these up by key and gets them from the host's App.xaml, which merges this dictionary.
    // Renaming or dropping one breaks views in other assemblies at runtime, not at compile time.
    internal class CommonConvertersTests
    {
        private static readonly string[] s_converterKeys =
        [
            "BoolToCollapsedConverter",
            "BoolToHiddenConverter",
            "InvBoolToHiddenConverter",
            "NullToVisibilityConverter",
            "ColourConverter_black_red",
            "BoolToColour_white_red",
            "BoolToColour_black_gray",
            "BoolToColour_white_gray",
            "InvBoolConverter",
            "BoolToChangedPrefixStr",
        ];

        [Test, Apartment(ApartmentState.STA)]
        public void The_shared_dictionary_has_every_app_wide_converter()
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            var dictionary = (ResourceDictionary)Application.LoadComponent(new Uri("/Shared.Ui;component/Common/ValueConverters/CommonConverters.xaml", UriKind.Relative));

            Assert.Multiple(() =>
            {
                foreach (var key in s_converterKeys)
                    Assert.That(dictionary[key], Is.InstanceOf<IValueConverter>(), key);
                Assert.That(dictionary["ViewTemplateDataSelector"], Is.InstanceOf<ViewTemplateDataSelector>());
            });
        }
    }
}
