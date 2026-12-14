using Moq;
using Shared.Core.ToolCreation;

namespace Shared.CoreTest.ToolCreation
{
    class EditorSaveServiceTests
    {
        class SaveableEditor(bool saves = true) : IEditorInterface, ISaveableEditor
        {
            public string DisplayName { get; set; } = "a.bmd";
            public bool HasUnsavedChanges { get; set; }
            public int Saves { get; private set; }
            public bool Save()
            {
                Saves++;
                return saves;
            }
            public void Close() { }
        }

        class SaveAsEditor(bool saves = true) : SaveableEditor(saves), ISaveAsEditor
        {
            public int SavesAs { get; private set; }
            public bool SaveAs()
            {
                SavesAs++;
                return saves;
            }
        }

        class Viewer : IEditorInterface
        {
            public string DisplayName { get; set; } = "a.twui.xml";
            public void Close() { }
        }

        static EditorSaveService Create(int currentEditor, params IEditorInterface[] tabs)
        {
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetAllEditors()).Returns(tabs.ToList());
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(currentEditor);
            return new EditorSaveService(editorManager.Object);
        }

        [Test]
        public void SaveCurrentEditor_saves_the_selected_tab_only()
        {
            var first = new SaveableEditor();
            var selected = new SaveableEditor();
            var service = Create(1, first, selected);

            Assert.That(service.SaveCurrentEditor(), Is.True);
            Assert.That((first.Saves, selected.Saves), Is.EqualTo((0, 1)));
        }

        [Test]
        public void SaveCurrentEditor_without_a_selected_tab_saves_nothing()
        {
            var editor = new SaveableEditor();

            Assert.That(Create(-1, editor).SaveCurrentEditor(), Is.False);
            Assert.That(Create(-1).SaveCurrentEditor(), Is.False);
            Assert.That(editor.Saves, Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Save_passes_on_whether_the_editor_saved(bool saves)
        {
            var editor = new SaveableEditor(saves);

            Assert.That(Create(-1).Save(editor), Is.EqualTo(saves));
            Assert.That(editor.Saves, Is.EqualTo(1));
        }

        [Test]
        public void An_editor_that_cant_be_saved_isnt_saveable_and_saves_nothing()
        {
            var service = Create(0, new Viewer());

            Assert.That(service.IsSaveable(service.CurrentEditor), Is.False);
            Assert.That(service.HasUnsavedChanges(service.CurrentEditor), Is.False);
            Assert.That(service.SaveCurrentEditor(), Is.False);
        }

        [Test]
        public void SaveCurrentEditorAs_saves_the_selected_tab_as_a_new_file_only()
        {
            var first = new SaveAsEditor();
            var selected = new SaveAsEditor();
            var service = Create(1, first, selected);

            Assert.That(service.CanSaveAs(selected), Is.True);
            Assert.That(service.SaveCurrentEditorAs(), Is.True);
            Assert.That((first.SavesAs, selected.SavesAs, selected.Saves), Is.EqualTo((0, 1, 0)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SaveAs_passes_on_whether_the_editor_saved(bool saves)
        {
            var editor = new SaveAsEditor(saves);

            Assert.That(Create(-1).SaveAs(editor), Is.EqualTo(saves));
            Assert.That(editor.SavesAs, Is.EqualTo(1));
        }

        [Test]
        public void An_editor_without_Save_As_isnt_saved_as_or_saved()
        {
            var editor = new SaveableEditor();
            var service = Create(0, editor);

            Assert.That(service.CanSaveAs(editor), Is.False);
            Assert.That(service.SaveCurrentEditorAs(), Is.False);
            Assert.That(editor.Saves, Is.Zero);
            Assert.That(Create(-1).SaveCurrentEditorAs(), Is.False);
        }

        [Test]
        public void SaveAllEditors_saves_every_tab_with_unsaved_changes_and_only_those()
        {
            var changed = new SaveableEditor { HasUnsavedChanges = true };
            var unchanged = new SaveableEditor();
            var alsoChanged = new SaveableEditor { HasUnsavedChanges = true };
            var service = Create(0, changed, new Viewer(), unchanged, alsoChanged);

            Assert.That(service.EditorsWithUnsavedChanges, Is.EqualTo(new IEditorInterface[] { changed, alsoChanged }));

            service.SaveAllEditors();

            Assert.That((changed.Saves, unchanged.Saves, alsoChanged.Saves), Is.EqualTo((1, 0, 1)));
        }

        [Test]
        public void SaveAllEditors_carries_on_after_a_tab_that_doesnt_save()
        {
            var failing = new SaveableEditor(saves: false) { HasUnsavedChanges = true };
            var next = new SaveableEditor { HasUnsavedChanges = true };

            Create(0, failing, next).SaveAllEditors();

            Assert.That((failing.Saves, next.Saves), Is.EqualTo((1, 1)));
        }

        [Test]
        public void Only_unsaved_changes_count_as_something_to_save()
        {
            var editor = new SaveableEditor();
            var service = Create(0, editor);

            Assert.That(service.IsSaveable(editor), Is.True);
            Assert.That(service.HasUnsavedChanges(editor), Is.False);

            editor.HasUnsavedChanges = true;
            Assert.That(service.HasUnsavedChanges(editor), Is.True);
            Assert.That(service.HasUnsavedChanges(null), Is.False);
        }
    }
}
