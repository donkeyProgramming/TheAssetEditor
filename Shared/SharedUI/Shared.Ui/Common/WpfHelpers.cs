using System.Windows;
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

        /// <summary>As <see cref="CommitFocusedTextBox()"/>, for when a menu opens over the window. The menu has the keyboard
        /// focus, but the window still counts the field as focused, so it hasn't written its value either.</summary>
        public static void CommitFocusedTextBox(Window window)
        {
            if (FocusManager.GetFocusedElement(window) is not TextBox textBox)
                return;

            // Only typed text: writing back a value that is shown rounded would change it
            var binding = textBox.GetBindingExpression(TextBox.TextProperty);
            if (binding != null && binding.IsDirty)
                binding.UpdateSource();
        }

        public static Rect GetElementBoundsRelativeToWindow(FrameworkElement element, Window window) =>
            element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));

        public static string DeduplicateUnderscores(string wtfWpf) => wtfWpf.Replace("__", "_");
        public static string DuplicateUnderscores(string wtfWpf) => wtfWpf.Replace("_", "__");
    }
}
