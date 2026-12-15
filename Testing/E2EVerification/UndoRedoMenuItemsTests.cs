using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.ToolCreation;

namespace E2EVerification
{
    // Edit > Undo and Redo: when they are greyed out, and that they act on the selected tab
    public class UndoRedoMenuItemsTests
    {
        class UndoRedoEditor : IEditorInterface, IUndoRedoEditor
        {
            public string DisplayName { get; set; } = "karl_franz.wsmodel";
            public bool CanUndo { get; set; }
            public bool CanRedo { get; set; }
            public void Undo() => (CanUndo, CanRedo) = (false, true);
            public void Redo() => (CanUndo, CanRedo) = (true, false);
            public void Close() { }
        }

        class Viewer : IEditorInterface
        {
            public string DisplayName { get; set; } = "a.twui.xml";
            public void Close() { }
        }

        static MenuBarViewModel EditMenu(AppTestRunner runner, params IEditorInterface[] tabs)
        {
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetAllEditors()).Returns(tabs.ToList());
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(tabs.Length - 1);
            var scope = runner.ServiceProvider.CreateScope();
            return ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, new EditorUndoRedoService(editorManager.Object));
        }

        static (bool Undo, bool Redo) Enabled(MenuBarViewModel menuBar) =>
            (menuBar.UndoCommand.CanExecute(null), menuBar.RedoCommand.CanExecute(null));

        [Test]
        public void Each_is_greyed_out_until_the_selected_tab_can_do_it()
        {
            using var runner = new AppTestRunner();
            var editor = new UndoRedoEditor();
            var menuBar = EditMenu(runner, new UndoRedoEditor { CanUndo = true, CanRedo = true }, editor);
            Assert.That(Enabled(menuBar), Is.EqualTo((false, false)));

            editor.CanUndo = true;
            Assert.That(Enabled(menuBar), Is.EqualTo((true, false)));

            menuBar.UndoCommand.Execute(null);
            Assert.That(Enabled(menuBar), Is.EqualTo((false, true)));

            menuBar.RedoCommand.Execute(null);
            Assert.That(Enabled(menuBar), Is.EqualTo((true, false)));
        }

        [Test]
        public void Opening_the_menu_tells_the_items_to_check_again()
        {
            using var runner = new AppTestRunner();
            var menuBar = EditMenu(runner, new UndoRedoEditor());
            var checks = new List<string>();
            menuBar.UndoCommand.CanExecuteChanged += (_, _) => checks.Add("Undo");
            menuBar.RedoCommand.CanExecuteChanged += (_, _) => checks.Add("Redo");

            menuBar.UpdateUndoRedoItems();

            Assert.That(checks, Is.EqualTo(new[] { "Undo", "Redo" }));
        }

        [Test]
        public void Both_are_greyed_out_without_a_tab_that_has_undo()
        {
            using var runner = new AppTestRunner();

            Assert.That(Enabled(EditMenu(runner)), Is.EqualTo((false, false)));
            Assert.That(Enabled(EditMenu(runner, new Viewer())), Is.EqualTo((false, false)));
        }
    }
}
