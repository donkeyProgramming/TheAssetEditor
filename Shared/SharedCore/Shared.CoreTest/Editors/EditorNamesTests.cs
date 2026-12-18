using Shared.Core.Editors;
using Shared.Core.Services;

namespace Shared.CoreTest.Editors
{
    public class EditorNamesTests
    {
        // A plugin's editor that the language has no MenuBar.Editors.<id> key for still gets a name in the Editors menu and
        // the "which editor?" dialog
        [Test]
        public void An_editor_without_a_language_key_goes_by_its_English_name()
        {
            var localization = new LocalizationManager();
            var editor = new EditorInfo(new EditorId("Hello_Editor"), "Hello Editor", typeof(object), typeof(object));

            Assert.That(EditorNames.LanguageKey(editor.Id), Is.EqualTo("MenuBar.Editors.Hello_Editor"));
            Assert.That(localization.GetEditorName(editor), Is.EqualTo("Hello Editor"));
        }

        [Test]
        public void A_kind_of_file_without_a_language_key_goes_by_its_editors_name()
        {
            var localization = new LocalizationManager();
            var editor = new EditorInfo(new EditorId("Hello_Editor"), "Hello Editor", typeof(object), typeof(object));

            Assert.That(EditorNames.NewFileLanguageKey(editor.Id), Is.EqualTo("MenuBar.File.NewFile.Hello_Editor"));
            Assert.That(localization.GetNewFileName(editor), Is.EqualTo("Hello Editor"));
        }
    }
}
