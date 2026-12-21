using System.Windows;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs
{
    public partial class NewProjectWindow : Window
    {
        private readonly LocalizationManager _localizationManager;

        public NewProjectDetails Project { get; }

        public NewProjectWindow(AssetEditorProjectFileService projectFileService, IFileSystemAccess fileSystemAccess, LocalizationManager localizationManager, bool isFromPackfile = false)
        {
            _localizationManager = localizationManager;
            Project = new NewProjectDetails(projectFileService, fileSystemAccess) { IsFromPackfile = isFromPackfile };
            InitializeComponent();
            Owner = Application.Current.MainWindow;

            CreateFolderCheckBox.IsChecked = Project.CreatesFolder;
            if (isFromPackfile)
            {
                Title = localizationManager.Get("NewProjectWindow.FromPackfileTitle");
                BrowsePackfileButton.Focus();
                return;
            }

            PackfileLabel.Visibility = Visibility.Collapsed;
            PackfileTextBox.Visibility = Visibility.Collapsed;
            BrowsePackfileButton.Visibility = Visibility.Collapsed;
            NameTextBox.Focus();
        }

        private void BrowsePackfile_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = _localizationManager.Get("NewProjectWindow.SelectPackfileDescription"),
                Filter = "Pack files (*.pack)|*.pack|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) == true)
                SetPackfile(dialog.FileName);
        }

        public void SetPackfile(string packfilePath)
        {
            Project.PackfilePath = packfilePath;
            PackfileTextBox.Text = Project.PackfilePath;
            NameTextBox.Text = Project.Name;
            ShowPaths();
        }

        private void Name_Changed(object sender, RoutedEventArgs e)
        {
            Project.Name = NameTextBox.Text;
            ShowPaths();
        }

        private void CreateFolder_Changed(object sender, RoutedEventArgs e)
        {
            Project.CreatesFolder = CreateFolderCheckBox.IsChecked == true;
            ShowPaths();
        }

        private void BrowseLocation_Click(object sender, RoutedEventArgs e)
        {
            if (BrowseForFolder("NewProjectWindow.SelectLocationDescription", Project.Location) is not string folder)
                return;

            Project.Location = folder;
            ShowPaths();
        }

        private void BrowseOutputFolder_Click(object sender, RoutedEventArgs e)
        {
            if (BrowseForFolder("NewProjectWindow.SelectOutputFolderDescription", Project.OutputFolder) is not string folder)
                return;

            Project.OutputFolder = folder;
            ShowPaths();
        }

        private string? BrowseForFolder(string descriptionKey, string initialFolder)
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = _localizationManager.Get(descriptionKey),
                UseDescriptionForTitle = true,
                SelectedPath = initialFolder
            };
            return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.SelectedPath : null;
        }

        private void ShowPaths()
        {
            LocationTextBox.Text = Project.Location;
            OutputFolderTextBox.Text = Project.OutputFolder;
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (Project.FindProblem() is string problem)
            {
                MessageBox.Show(this, string.Format(_localizationManager.Get(problem), Project.FolderPath), _localizationManager.Get("NewProjectWindow.ErrorTitle"));
                return;
            }

            if (IsSameFolder(Project.FolderPath, Project.OutputFolder)
                && MessageBox.Show(this, _localizationManager.Get("NewProjectWindow.OutputFolderSameAsProjectWarning"), _localizationManager.Get("NewProjectWindow.WarningTitle"), MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
                return;

            Project.EnablePackFileCorruptionDetection = EnablePackFileCorruptionDetectionCheckBox.IsChecked == true;
            DialogResult = true;
        }

        private static bool IsSameFolder(string firstFolderPath, string secondFolderPath)
        {
            var firstFullPath = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(firstFolderPath));
            var secondFullPath = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(secondFolderPath));
            return string.Equals(firstFullPath, secondFullPath, StringComparison.OrdinalIgnoreCase);
        }
    }
}
