using AssetEditor.ViewModels;
using Editors.BmdEditor;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;
using Shared.Core.Services;

namespace E2EVerification
{
    // File > Close Editor, on real editors
    [Apartment(ApartmentState.STA)]
    public class CloseEditorMenuItemTests
    {
        [Test]
        public void Closes_the_selected_tab_and_is_greyed_out_without_one()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();
            var editorManager = runner.ServiceProvider.GetRequiredService<IEditorManager>();
            Assert.That(menuBar.CloseCurrentEditorCommand.CanExecute(null), Is.False);

            var selected = editorManager.Create(BmdEditorPlugin.BmdEditor);
            var other = editorManager.Create(BmdEditorPlugin.BmdEditor);
            editorManager.SetEditorAsCurrent(selected);
            Assert.That(menuBar.CloseCurrentEditorCommand.CanExecute(null), Is.True);

            menuBar.CloseCurrentEditorCommand.Execute(null);

            Assert.That(editorManager.GetAllEditors(), Is.EqualTo(new[] { other }));
        }

        [TestCase(ShowMessageBoxResult.Cancel, 1)]
        [TestCase(ShowMessageBoxResult.OK, 0)]
        public void Asks_first_when_there_are_unsaved_changes(ShowMessageBoxResult answer, int openTabs)
        {
            using var runner = new AppTestRunner();
            runner.CreateCaContainer();
            runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(answer);
            using var scope = runner.ServiceProvider.CreateScope();
            var editorManager = runner.ServiceProvider.GetRequiredService<IEditorManager>();
            scope.ServiceProvider.GetRequiredService<EditorNewFileService>().NewFile(BmdEditorPlugin.BmdEditor);

            scope.ServiceProvider.GetRequiredService<MenuBarViewModel>().CloseCurrentEditorCommand.Execute(null);

            runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            Assert.That(editorManager.GetAllEditors(), Has.Count.EqualTo(openTabs));
        }

        [Test]
        public void Opening_the_menu_tells_the_item_to_check_again()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();
            var hasChecked = false;
            menuBar.CloseCurrentEditorCommand.CanExecuteChanged += (_, _) => hasChecked = true;

            menuBar.UpdateCloseEditorItem();

            Assert.That(hasChecked, Is.True);
        }
    }
}
