using System.Windows.Controls;

namespace Editors.HelloEditor.TextEditor
{
    // The host creates editor views itself, with a parameterless constructor, so a view can't take services
    public partial class HelloTextView : UserControl
    {
        public HelloTextView()
        {
            InitializeComponent();
            DataContextChanged += (_, _) => (DataContext as HelloTextViewModel)?.SetTextBox(EditedText);
        }
    }
}
