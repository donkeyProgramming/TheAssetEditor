using Editors.Shared.Core.Editors.TextEditor;
using ICSharpCode.AvalonEdit;
using Microsoft.Xaml.Behaviors;

namespace Test.Editors.Shared.Core
{
    [Apartment(ApartmentState.STA)]
    public class AvalonEditBehaviourTests
    {
        [Test]
        public void EachEditIsOneUndoStep_AndTheLoadedTextIsTheFirst()
        {
            var textBox = new TextEditor();
            var behaviour = new AvalonEditBehaviour();
            Interaction.GetBehaviors(textBox).Add(behaviour);

            behaviour.GiveMeTheText = "<a/>";
            Assert.That(textBox.Text, Is.EqualTo("<a/>"));
            Assert.That(textBox.CanUndo, Is.False);

            textBox.Document.Insert(4, "<b/>");
            textBox.Document.Insert(8, "<c/>");
            Assert.That(behaviour.GiveMeTheText, Is.EqualTo("<a/><b/><c/>"));

            textBox.Undo();
            Assert.That(behaviour.GiveMeTheText, Is.EqualTo("<a/><b/>"));
            textBox.Undo();
            Assert.That(behaviour.GiveMeTheText, Is.EqualTo("<a/>"));
            Assert.That(textBox.CanUndo, Is.False);

            textBox.Redo();
            textBox.Redo();
            Assert.That(behaviour.GiveMeTheText, Is.EqualTo("<a/><b/><c/>"));
        }
    }
}
