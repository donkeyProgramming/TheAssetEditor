using System.Windows;
using System.Windows.Threading;
using Microsoft.Xna.Framework;
using Shared.Ui.BaseDialogs.ColourPickerButton;
using Color = System.Windows.Media.Color;

namespace Shared.UiTest.BaseDialogs
{
    [Apartment(ApartmentState.STA)]
    public class ColourPickerButtonTests
    {
        // Putting a picker away used to write its colour back, a little darker each time
        [Test]
        public void Only_picking_a_colour_changes_it()
        {
            var changes = new List<Vector3>();
            var colour = new ColourPickerViewModel(new Vector3(1, 0.5f, 0.3f), changes.Add);
            var view = new ColourPickerButtonView { DataContext = colour };
            var window = new Window { Content = view, ShowActivated = false, ShowInTaskbar = false, Left = -10000 };
            window.Show();
            Pump();

            view.DataContext = null;
            Pump();
            Assert.That(changes, Is.Empty, "shown, then put away");

            view.DataContext = colour;
            Pump();
            Assert.That(changes, Is.Empty, "shown again");
            ((ColorPicker.PortableColorPicker)view.Content).SelectedColor = Color.FromRgb(128, 64, 0);
            Assert.That(changes, Is.Not.Empty);
            Assert.That(changes[^1], Is.EqualTo(new Vector3(0.5f, 0.25f, 0)));
            Assert.That(colour.SelectedColour, Is.EqualTo(new Vector3(0.5f, 0.25f, 0)));
            window.Close();
        }

        static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    }
}
