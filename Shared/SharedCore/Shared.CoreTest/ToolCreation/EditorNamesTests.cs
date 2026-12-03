using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace Shared.CoreTest.ToolCreation
{
    public class EditorNamesTests
    {
        // A plugin's editor that the language has no MenuBar.Tools.<id> key for still gets a name in the Tools menu and
        // the "which editor?" dialog
        [Test]
        public void An_editor_without_a_language_key_goes_by_its_English_name()
        {
            var localization = new LocalizationManager();
            var editor = new EditorInfo(new EditorId("Hello_Editor"), "Hello Editor", typeof(object), typeof(object));

            Assert.That(EditorNames.LanguageKey(editor.Id), Is.EqualTo("MenuBar.Tools.Hello_Editor"));
            Assert.That(localization.GetEditorName(editor), Is.EqualTo("Hello Editor"));
        }
    }
}
