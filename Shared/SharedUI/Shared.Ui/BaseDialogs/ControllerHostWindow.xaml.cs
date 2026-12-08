using System;
using System.Windows;

namespace CommonControls.BaseDialogs
{
    /// <summary>
    /// Interaction logic for ControllerHostWindow.xaml
    /// </summary>
    public partial class ControllerHostWindow : Window
    {
        public ControllerHostWindow()
        {
            InitializeComponent();
        }

        public ControllerHostWindow(bool alwaysTopMost = false, ResizeMode resizeMode = ResizeMode.NoResize)
        {
            if (alwaysTopMost)
                Deactivated += Window_Deactivated;

            ResizeMode = resizeMode;
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            Window window = (Window)sender;
            window.Topmost = true;
        }
    }
}
