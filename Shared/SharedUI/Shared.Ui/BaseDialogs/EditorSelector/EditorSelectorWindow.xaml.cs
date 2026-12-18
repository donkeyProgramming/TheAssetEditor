using System.Windows;

namespace Shared.Ui.BaseDialogs.EditorSelector
{
    /// <summary>
    /// Interaction logic for EditorSelectorWindow.xaml
    /// </summary>
    public partial class EditorSelectorWindow : Window
    {
        public EditorSelectorWindow()
        {
            InitializeComponent();
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }
    }
}
