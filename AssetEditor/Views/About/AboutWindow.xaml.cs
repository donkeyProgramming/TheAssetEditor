using System.Windows;

namespace AssetEditor.Views.About
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();
        }

        // With the custom window style, a window sized to its content first draws at its old size, which leaves black
        // strips along the right and bottom until something redraws it
        private void Window_OnContentRendered(object sender, EventArgs e)
        {
            InvalidateVisual();
        }
    }
}
