using System.Windows;
using System.Windows.Input;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs
{
    public partial class NewProjectWindow : Window
    {
        public string PackName => string.IsNullOrWhiteSpace(SelectedFolderPath) ? string.Empty : System.IO.Path.GetFileName(SelectedFolderPath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
        public string? SelectedFolderPath { get; private set; }
        public string? SelectedOutputFolderPath { get; private set; }
        public bool EnablePackFileCorruptionDetection => EnablePackFileCorruptionDetectionCheckBox.IsChecked == true;

        private readonly AssetEditorProjectFileService _projectFileService;
        private readonly LocalizationManager _localizationManager;

        public NewProjectWindow(AssetEditorProjectFileService projectFileService, LocalizationManager localizationManager)
        {
            _projectFileService = projectFileService;
            _localizationManager = localizationManager;
            InitializeComponent();
            Owner = Application.Current.MainWindow;
        }

        private void BrowseProjectFolder_Click(object sender, RoutedEventArgs e)
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = _localizationManager.Get("NewProjectWindow.SelectProjectFolderDescription"),
                UseDescriptionForTitle = true
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                if (_projectFileService.Find(dialog.SelectedPath).Count > 0)
                {
                    MessageBox.Show(_localizationManager.Get("NewProjectWindow.ProjectAlreadyExists"), _localizationManager.Get("NewProjectWindow.ErrorTitle"));
                    return;
                }

                SelectedFolderPath = dialog.SelectedPath;
                ProjectFolderTextBox.Text = SelectedFolderPath;

                SelectedOutputFolderPath = System.IO.Directory.GetParent(SelectedFolderPath)?.FullName ?? SelectedFolderPath;
                OutputFolderTextBox.Text = SelectedOutputFolderPath;
            }
        }

        private void BrowseOutputFolder_Click(object sender, RoutedEventArgs e)
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = _localizationManager.Get("NewProjectWindow.SelectOutputFolderDescription"),
                UseDescriptionForTitle = true,
                SelectedPath = SelectedOutputFolderPath ?? SelectedFolderPath ?? string.Empty
            };

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                SelectedOutputFolderPath = dialog.SelectedPath;
                OutputFolderTextBox.Text = SelectedOutputFolderPath;

                if (IsSameFolder(SelectedFolderPath, SelectedOutputFolderPath))
                    MessageBox.Show(_localizationManager.Get("NewProjectWindow.OutputFolderSameAsProjectWarning"), _localizationManager.Get("NewProjectWindow.WarningTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(SelectedFolderPath))
            {
                MessageBox.Show(_localizationManager.Get("NewProjectWindow.NoProjectFolderSelected"), _localizationManager.Get("NewProjectWindow.ErrorTitle"));
                return;
            }

            if (string.IsNullOrWhiteSpace(SelectedOutputFolderPath))
            {
                MessageBox.Show(_localizationManager.Get("NewProjectWindow.NoOutputFolderSelected"), _localizationManager.Get("NewProjectWindow.ErrorTitle"));
                return;
            }

            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void Key_Down(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                DialogResult = true;
                Close();
            }
        }

        private static bool IsSameFolder(string? firstFolderPath, string? secondFolderPath)
        {
            if (string.IsNullOrWhiteSpace(firstFolderPath) || string.IsNullOrWhiteSpace(secondFolderPath))
                return false;

            var firstFullPath = System.IO.Path.GetFullPath(firstFolderPath).TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
            var secondFullPath = System.IO.Path.GetFullPath(secondFolderPath).TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);

            return string.Equals(firstFullPath, secondFullPath, System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
