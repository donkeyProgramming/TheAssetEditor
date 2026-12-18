using System.Windows;
using Microsoft.Xaml.Behaviors;

namespace Editors.Shared.Core.Editors.TextEditor
{
    public sealed class AvalonEditBehaviour : Behavior<ICSharpCode.AvalonEdit.TextEditor>
    {
        public static readonly DependencyProperty GiveMeTheTextProperty =
            DependencyProperty.Register("GiveMeTheText", typeof(string), typeof(AvalonEditBehaviour),
            new FrameworkPropertyMetadata(default(string), FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, PropertyChangedCallback));

        public string GiveMeTheText
        {
            get { return (string)GetValue(GiveMeTheTextProperty); }
            set { SetValue(GiveMeTheTextProperty, value); }
        }

        protected override void OnAttached()
        {
            base.OnAttached();
            if (AssociatedObject != null)
                AssociatedObject.TextChanged += AssociatedObjectOnTextChanged;
        }

        protected override void OnDetaching()
        {
            base.OnDetaching();
            if (AssociatedObject != null)
                AssociatedObject.TextChanged -= AssociatedObjectOnTextChanged;
        }

        private void AssociatedObjectOnTextChanged(object sender, EventArgs eventArgs)
        {
            var textEditor = sender as ICSharpCode.AvalonEdit.TextEditor;
            if (textEditor != null)
            {
                if (textEditor.Document != null)
                    GiveMeTheText = textEditor.Document.Text;
            }
        }

        private static void PropertyChangedCallback(
            DependencyObject dependencyObject,
            DependencyPropertyChangedEventArgs dependencyPropertyChangedEventArgs)
        {
            var behavior = dependencyObject as AvalonEditBehaviour;
            if (behavior.AssociatedObject != null)
            {
                var editor = behavior.AssociatedObject as ICSharpCode.AvalonEdit.TextEditor;
                var text = dependencyPropertyChangedEventArgs.NewValue?.ToString();

                // Typing comes back here with the text the box already has; setting it again would be a second undo step
                if (editor.Document != null && text != null && text != editor.Document.Text)
                {
                    var caretOffset = editor.CaretOffset;
                    editor.Document.Text = text;

                    // Another document's text, so there is nothing to undo
                    editor.Document.UndoStack.ClearAll();

                    if (caretOffset >= editor.Text.Length)
                        caretOffset = 0;
                    editor.CaretOffset = caretOffset;
                }
            }
        }
    }
}
