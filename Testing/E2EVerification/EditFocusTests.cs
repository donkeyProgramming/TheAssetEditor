using System.Windows.Input;
using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;

namespace E2EVerification
{
    public class EditFocusTests
    {
        [TestCase(EditArea.FileExplorer)]
        [TestCase(EditArea.PluginPanel)]
        [TestCase(null)]
        public void Editor_commands_are_only_available_while_the_editor_has_focus(EditArea? area)
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var history = new Mock<IUndoRedoEditor>();
            var clipboard = history.As<ICopyPasteEditor>();
            var deletion = history.As<IDeleteEditor>();
            history.SetupGet(x => x.CanUndo).Returns(true);
            history.SetupGet(x => x.CanRedo).Returns(true);
            clipboard.SetupGet(x => x.CanCopy).Returns(true);
            clipboard.SetupGet(x => x.CanPaste).Returns(true);
            deletion.SetupGet(x => x.CanDelete).Returns(true);

            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(history.Object);
            var focus = new EditFocus(editorManager.Object);
            using var menu = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider,
                new EditorUndoRedoService(focus), new EditorCopyPasteService(focus), new EditorDeleteService(focus));
            ICommand[] commands = [menu.UndoCommand, menu.RedoCommand, menu.CopyCommand, menu.PasteCommand, menu.DeleteCommand];

            menu.UpdateEditItems();
            Assert.That(commands.Select(x => x.CanExecute(null)), Is.All.True);

            focus.Area = area;
            menu.UpdateEditItems();
            Assert.That(commands.Select(x => x.CanExecute(null)), Is.All.False);
            foreach (var command in commands)
                command.Execute(null);

            history.Verify(x => x.Undo(), Times.Never);
            history.Verify(x => x.Redo(), Times.Never);
            clipboard.Verify(x => x.Copy(), Times.Never);
            clipboard.Verify(x => x.Paste(), Times.Never);
            deletion.Verify(x => x.Delete(), Times.Never);

            focus.Area = EditArea.Editor;
            menu.UpdateEditItems();
            Assert.That(commands.Select(x => x.CanExecute(null)), Is.All.True);

            editorManager.Setup(x => x.GetCurrentEditor()).Returns((IEditor?)null);
            menu.UpdateEditItems();
            Assert.That(commands.Select(x => x.CanExecute(null)), Is.All.False);
        }
    }
}
