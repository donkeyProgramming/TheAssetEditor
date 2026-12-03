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

            // Fits the window on the screen; the settings scroll above the Save button
            MaxHeight = SystemParameters.WorkArea.Height;
            Loaded += KeepBottomOnScreen;
        }

        // Windows places a new window down and to the right of the last one, which can push the Save button off the
        // bottom of a window this tall
        private void KeepBottomOnScreen(object sender, RoutedEventArgs e)
        {
            var area = SystemParameters.WorkArea;
            if (double.IsNaN(Top) == false && Top + ActualHeight > area.Bottom)
                Top = Math.Max(area.Top, area.Bottom - ActualHeight);
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_OnContentRendered(object sender, EventArgs e)
        {
            InvalidateVisual();
        }
    }
}
