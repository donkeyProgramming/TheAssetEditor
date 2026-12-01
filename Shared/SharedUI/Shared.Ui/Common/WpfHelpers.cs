using System.Windows.Controls;
using System.Windows.Input;

namespace Shared.Ui.Common
{
    public static class WpfHelpers
    {
        /// <summary>Toolbar buttons don't take focus, so a field being typed in hasn't written its value yet. Call
        /// before Undo/Redo so the typed value becomes its own step instead of being lost or landing on the undone state.</summary>
        public static void CommitFocusedTextBox()
        {
            if (Keyboard.FocusedElement is TextBox textBox)
                textBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        }

        public static string DeduplicateUnderscores(string wtfWpf) => wtfWpf.Replace("__", "_");
        public static string DuplicateUnderscores(string wtfWpf) => wtfWpf.Replace("_", "__");
    }
}
