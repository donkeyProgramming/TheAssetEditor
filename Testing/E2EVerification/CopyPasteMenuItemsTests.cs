using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;

namespace E2EVerification
{
    public class CopyPasteMenuItemsTests
    {
        static (bool Copy, bool Paste) Enabled(MenuBarViewModel menuBar) =>
            (menuBar.CopyCommand.CanExecute(null), menuBar.PasteCommand.CanExecute(null));

        [Test]
        public void Each_command_checks_what_the_selected_editor_can_do()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var editor = new Mock<ICopyPasteEditor>();
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(editor.Object);
            using var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, new EditorCopyPasteService(new EditFocus(editorManager.Object)));

            Assert.That(Enabled(menuBar), Is.EqualTo((false, false)));

            editor.SetupGet(x => x.CanCopy).Returns(true);
            Assert.That(Enabled(menuBar), Is.EqualTo((true, false)));
            menuBar.CopyCommand.Execute(null);
            editor.Verify(x => x.Copy(), Times.Once);

            editor.SetupGet(x => x.CanCopy).Returns(false);
            editor.SetupGet(x => x.CanPaste).Returns(true);
            Assert.That(Enabled(menuBar), Is.EqualTo((false, true)));
            menuBar.PasteCommand.Execute(null);
            editor.Verify(x => x.Paste(), Times.Once);
        }

        [Test]
        public void Both_are_greyed_out_without_a_selected_tab()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();

            Assert.That(Enabled(menuBar), Is.EqualTo((false, false)));
        }

        [Test]
        public void Opening_the_menu_tells_both_items_to_check_again()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();
            var checks = new List<string>();
            menuBar.CopyCommand.CanExecuteChanged += (_, _) => checks.Add("Copy");
            menuBar.PasteCommand.CanExecuteChanged += (_, _) => checks.Add("Paste");

            menuBar.UpdateEditItems();

            Assert.That(checks, Is.EqualTo(new[] { "Copy", "Paste" }));
        }
    }
}
