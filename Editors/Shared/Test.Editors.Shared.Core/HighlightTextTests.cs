using Editors.Shared.Core.Editors.TextEditor;
using ICSharpCode.AvalonEdit;

namespace Test.Editors.Shared.Core
{
    [Apartment(ApartmentState.STA)]
    public class HighlightTextTests
    {
        [TestCase(1, 1, 2, "b/")]
        [TestCase(2, 0, 40, "c/>")]
        public void The_text_at_an_error_is_selected(int lineNumber, int offset, int length, string selected)
        {
            var textBox = new TextEditor { Text = "<b/>\nc/>" };

            TextEditorView.HighlightText(textBox, lineNumber, offset, length);

            Assert.That(textBox.SelectedText, Is.EqualTo(selected));
        }

        // Where the XML reader says an error is, for a missing closing tag and for no text at all
        [TestCase("<a>", 1, 4)]
        [TestCase("", 0, 0)]
        [TestCase("<a>", 9, 0)]
        public void An_error_outside_the_text_puts_the_cursor_at_the_nearest_place_in_it(string text, int lineNumber, int offset)
        {
            var textBox = new TextEditor { Text = text };

            TextEditorView.HighlightText(textBox, lineNumber, offset, 0);

            Assert.That(textBox.SelectionLength, Is.Zero);
        }
    }
}
