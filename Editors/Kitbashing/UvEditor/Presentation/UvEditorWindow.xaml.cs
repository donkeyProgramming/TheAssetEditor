using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WindowHandling;

namespace Editors.KitbasherEditor.UvEditor.Presentation
{
    public partial class UvEditorWindow : AssetEditorWindow
    {
        public UvEditorViewModel ViewModel { get; }

        public UvEditorWindow(UvEditorViewModel viewModel)
        {
            InitializeComponent();
            ViewModel = viewModel;
            DataContext = viewModel;
        }

        private void FitButton_Click(object sender, RoutedEventArgs e) => UvView.Fit();

        private void UndoButton_Click(object sender, RoutedEventArgs e) => ViewModel.Undo();

        private void RedoButton_Click(object sender, RoutedEventArgs e) => ViewModel.Redo();

        private void SplitButton_Click(object sender, RoutedEventArgs e) => ViewModel.Split();

        private void WeldButton_Click(object sender, RoutedEventArgs e) => ViewModel.Weld();
        private void StackButton_Click(object sender, RoutedEventArgs e) => ViewModel.Stack();

        /// <summary>Enter applies the typed value, Escape puts the current one back.</summary>
        private void CenterBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not TextBox box)
                return;

            if (e.Key == Key.Enter)
            {
                box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                UvView.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
                UvView.Focus();
                e.Handled = true;
            }
        }
    }
}
