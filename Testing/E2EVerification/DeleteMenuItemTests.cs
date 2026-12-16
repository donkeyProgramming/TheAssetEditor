using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;

namespace E2EVerification
{
    public class DeleteMenuItemTests
    {
        [Test]
        public void Delete_is_greyed_out_until_the_selected_editor_can_delete()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var editor = new Mock<IDeleteEditor>();
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(editor.Object);
            using var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, new EditorDeleteService(new EditFocus(editorManager.Object)));

            Assert.That(menuBar.DeleteCommand.CanExecute(null), Is.False);

            editor.SetupGet(x => x.CanDelete).Returns(true);
            Assert.That(menuBar.DeleteCommand.CanExecute(null), Is.True);
            menuBar.DeleteCommand.Execute(null);

            editor.Verify(x => x.Delete(), Times.Once);
        }

        [Test]
        public void Delete_is_greyed_out_without_a_selected_tab()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();

            Assert.That(menuBar.DeleteCommand.CanExecute(null), Is.False);
        }

        [Test]
        public void Opening_the_menu_tells_Delete_to_check_again()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();
            var checks = 0;
            menuBar.DeleteCommand.CanExecuteChanged += (_, _) => checks++;

            menuBar.UpdateEditItems();

            Assert.That(checks, Is.EqualTo(1));
        }
    }
}
