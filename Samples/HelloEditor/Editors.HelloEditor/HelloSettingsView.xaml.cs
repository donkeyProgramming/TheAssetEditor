using System.Windows.Controls;

namespace Editors.HelloEditor
{
    // Like an editor's view, the host creates it with its parameterless constructor and sets its DataContext
    public partial class HelloSettingsView : UserControl
    {
        public HelloSettingsView()
        {
            InitializeComponent();
        }
    }
}
