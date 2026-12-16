using Moq;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.TestUtility;

namespace Shared.CoreTest.Editors
{
    class EditorUndoRedoServiceTests
    {
        class UndoRedoEditor : IUndoRedoEditor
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

        class Viewer : IEditor
        {
            public string DisplayName { get; set; } = "a.twui.xml";
            public void Close() { }
        }

        static EditorUndoRedoService Create(EditFocus focus) => new(focus, PackFileServiceTestHelper.CreateHistory(PackFileServiceTestHelper.Create()));

        static EditorUndoRedoService Create(int currentEditor, params IEditor[] tabs)
        {
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(tabs.ElementAtOrDefault(currentEditor));
            return Create(new EditFocus(editorManager.Object));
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

        [Test]
        public void The_File_Explorers_steps_are_used_while_it_has_focus()
        {
            var packFileService = PackFileServiceTestHelper.Create(enforceGameFilesMustBeLoaded: false);
            var pack = packFileService.AddContainer(PackFileServiceTestHelper.CreatePackFile("mod"))!;
            var history = PackFileServiceTestHelper.CreateHistory(packFileService);
            using (history.Record("Import \"sword.dds\""))
                packFileService.AddFilesToPack(pack, [new NewPackFileEntry("units", PackFile.CreateFromASCII("sword.dds", ""))]);
            var editor = new UndoRedoEditor { CanUndo = true, CanRedo = true };
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(editor);
            var focus = new EditFocus(editorManager.Object) { Area = EditArea.FileExplorer };
            var service = new EditorUndoRedoService(focus, history);

            Assert.That((service.CanUndo, service.CanRedo), Is.EqualTo((true, false)));
            Assert.That(service.UndoDescription, Is.EqualTo("Import \"sword.dds\""));

            service.Undo();
            Assert.That(pack.GetFileCount(), Is.Zero);
            Assert.That(service.RedoDescription, Is.EqualTo("Import \"sword.dds\""));

            service.Redo();
            Assert.That(pack.GetFileCount(), Is.EqualTo(1));
            Assert.That((editor.Undos, editor.Redos), Is.EqualTo((0, 0)));

            focus.Area = EditArea.Editor;
            service.Undo();
            Assert.That((editor.Undos, pack.GetFileCount()), Is.EqualTo((1, 1)));
        }

        [Test]
        public void Editors_can_leave_both_descriptions_out()
        {
            var service = Create(0, new UndoRedoEditor { CanUndo = true, CanRedo = true });

            Assert.That(service.UndoDescription, Is.Null);
            Assert.That(service.RedoDescription, Is.Null);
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
                Assert.That(service.UndoDescription, Is.Null);
                Assert.That(service.RedoDescription, Is.Null);
                Assert.That(service.Undo, Throws.Nothing);
                Assert.That(service.Redo, Throws.Nothing);
            }
        }
    }
}
