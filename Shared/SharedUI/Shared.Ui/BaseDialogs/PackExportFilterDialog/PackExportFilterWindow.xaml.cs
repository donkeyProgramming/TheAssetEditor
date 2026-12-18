using System.Windows;

namespace Shared.Ui.BaseDialogs.PackExportFilterDialog
{
    public partial class PackExportFilterWindow : Window
    {
        private readonly PackExportFilterViewModel _viewModel;

        public PackExportFilterWindow(PackExportFilterViewModel viewModel)
        {
            InitializeComponent();
            _viewModel = viewModel;
            DataContext = viewModel;
            Owner = Application.Current.MainWindow;
        }

        private void SelectAllFolders_Click(object sender, RoutedEventArgs e) => _viewModel.SetAllRootFolders(true);
        private void DeselectAllFolders_Click(object sender, RoutedEventArgs e) => _viewModel.SetAllRootFolders(false);
        private void SelectAllExtensions_Click(object sender, RoutedEventArgs e) => _viewModel.SetAllExtensions(true);
        private void DeselectAllExtensions_Click(object sender, RoutedEventArgs e) => _viewModel.SetAllExtensions(false);

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
