using System;
using System.Windows;

namespace AssetEditor.Views.Settings
{
    /// <summary>
    /// Interaction logic for SettingsWindow.xaml
    /// </summary>
    public partial class SettingsWindow : Window
    {
        public SettingsWindow()
        {
            InitializeComponent();

            // Fits the window on the screen; the settings scroll above the Save button. The XAML centres it, so a window
            // this tall isn't placed down and to the right of the last one, with the Save button off the screen.
            MaxHeight = SystemParameters.WorkArea.Height;
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.SettingsViewModel viewModel && viewModel.ResetToDefaults())
                Close();
        }

        private void Window_OnContentRendered(object sender, EventArgs e)
        {
            // The window opens sized to the General tab. Keep that size, so switching to the Plugins tab doesn't resize it:
            // the plugin list fills the same space instead.
            SizeToContent = SizeToContent.Manual;
            InvalidateVisual();
        }
    }
}
