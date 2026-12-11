using System.Windows;
using WindowHandling;

namespace Editors.KitbasherEditor.ChildEditors.PinTool.Presentation
{
    public partial class PinToolWindow : AssetEditorWindow
    {
        private readonly PinToolViewModel _viewModel;

        public PinToolWindow(PinToolViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
            _viewModel = viewModel;
        }

        private void OnApplyClick(object sender, RoutedEventArgs e)
        {
            var res = _viewModel.Apply();
            if (res == true)
                Close();
        }
    }
}
