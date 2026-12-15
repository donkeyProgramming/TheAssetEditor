using Moq;
using Shared.Core.ToolCreation;

namespace Shared.CoreTest.ToolCreation
{
    class EditorUndoRedoServiceTests
    {
        class UndoRedoEditor : IEditorInterface, IUndoRedoEditor
        {
            public string DisplayName { get; set; } = "a.bmd";
            public bool CanUndo { get; set; }
            public bool CanRedo { get; set; }
            public int Undos { get; private set; }
            public int Redos { get; private set; }
            public void Undo() => Undos++;
            public void Redo() => Redos++;
            public void Close() { }
        }

        class Viewer : IEditorInterface
        {
            public string DisplayName { get; set; } = "a.twui.xml";
            public void Close() { }
        }

        static EditorUndoRedoService Create(int currentEditor, params IEditorInterface[] tabs)
        {
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetAllEditors()).Returns(tabs.ToList());
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(currentEditor);
            return new EditorUndoRedoService(editorManager.Object);
        }

        [Test]
        public void Undo_and_Redo_act_on_the_selected_tab_only()
        {
            var first = new UndoRedoEditor { CanUndo = true, CanRedo = true };
            var selected = new UndoRedoEditor { CanUndo = true, CanRedo = true };
            var service = Create(1, first, selected);

            service.Undo();
            Assert.That((first.Undos, selected.Undos, selected.Redos), Is.EqualTo((0, 1, 0)));

            service.Redo();
            Assert.That((first.Redos, selected.Undos, selected.Redos), Is.EqualTo((0, 1, 1)));
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void Only_what_the_selected_tab_can_do_is_available(bool canUndo, bool canRedo)
        {
            var editor = new UndoRedoEditor { CanUndo = canUndo, CanRedo = canRedo };
            var service = Create(0, editor);

            Assert.That((service.CanUndo, service.CanRedo), Is.EqualTo((canUndo, canRedo)));

            service.Undo();
            service.Redo();
            Assert.That((editor.Undos, editor.Redos), Is.EqualTo((canUndo ? 1 : 0, canRedo ? 1 : 0)));
        }

        [Test]
        public void Nothing_is_available_without_a_selected_tab_that_has_undo()
        {
            foreach (var service in new[] { Create(-1), Create(-1, new UndoRedoEditor { CanUndo = true, CanRedo = true }), Create(0, new Viewer()) })
            {
                Assert.That((service.CanUndo, service.CanRedo), Is.EqualTo((false, false)));
                Assert.That(service.Undo, Throws.Nothing);
                Assert.That(service.Redo, Throws.Nothing);
            }
        }
    }
}
