using System.Windows;
using Shared.Ui.BaseDialogs.StandardDialog;

namespace Shared.UiTest.BaseDialogs.StandardDialog
{
    [Apartment(ApartmentState.STA)]
    public class ErrorWindowOwnerTests
    {
        // An error while the main window is set up, as when a plugin breaks a part of it
        [Test]
        public void A_main_window_that_hasnt_shown_yet_doesnt_own_the_error_window()
        {
            var errorWindow = new Window();
            var mainWindow = new Window();

            Assert.Throws<InvalidOperationException>(() => errorWindow.Owner = mainWindow, "what WPF does");
            Assert.That(StandardDialogs.ErrorWindowOwner(errorWindow, mainWindow), Is.Null);
        }

        [Test]
        public void The_error_window_doesnt_own_itself()
        {
            var errorWindow = new Window();

            Assert.That(StandardDialogs.ErrorWindowOwner(errorWindow, errorWindow), Is.Null);
        }

        [Test]
        public void The_main_window_owns_the_error_window_once_it_shows()
        {
            var mainWindow = new Window { Left = -10000, Top = -10000, Width = 10, Height = 10, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
            mainWindow.Show();
            try
            {
                Assert.That(StandardDialogs.ErrorWindowOwner(new Window(), mainWindow), Is.SameAs(mainWindow));
            }
            finally
            {
                mainWindow.Close();
            }
        }
    }
}
