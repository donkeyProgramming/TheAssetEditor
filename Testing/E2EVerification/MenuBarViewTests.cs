using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AssetEditor.ViewModels;
using AssetEditor.Views;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;

namespace E2EVerification
{
    [Apartment(ApartmentState.STA)]
    public class MenuBarViewTests
    {
        // An editor with tables only sees a typed value once the field has lost focus to the menu (EditWatcher)
        [Test]
        public void Save_and_Undo_are_available_for_an_edit_found_just_after_their_menu_opened()
        {
            using var runner = new AppTestRunner();
            runner.CreateOutputPack();
            using var scope = runner.ServiceProvider.CreateScope();
            var isEdited = false;
            var editor = new Mock<IUndoRedoEditor>();
            editor.SetupGet(x => x.DisplayName).Returns("set.bin");
            editor.SetupGet(x => x.CanUndo).Returns(() => isEdited);
            editor.As<ISaveEditor>().SetupGet(x => x.HasUnsavedChanges).Returns(() => isEdited);
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(editor.Object);
            editorManager.Setup(x => x.GetAllEditors()).Returns([]);
            using var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider,
                ActivatorUtilities.CreateInstance<EditorSaveService>(scope.ServiceProvider, editorManager.Object),
                ActivatorUtilities.CreateInstance<EditorUndoRedoService>(scope.ServiceProvider, new EditFocus(editorManager.Object)));
            var main = scope.ServiceProvider.GetRequiredService<MainViewModel>();
            main.MenuBar = menuBar;
            var view = new MenuBarView { DataContext = main };
            var window = new Window { Content = view, Width = 600, Height = 100, Left = -5000, Top = -5000, ShowInTaskbar = false, ShowActivated = false };
            window.Show();
            try
            {
                Assert.That(IsEnabledAfterAnEdit("FileMenu", menuBar.SaveCurrentEditorCommand), Is.True);
                Assert.That(IsEnabledAfterAnEdit("EditMenu", menuBar.UndoCommand), Is.True);
            }
            finally
            {
                window.Close();
            }

            bool IsEnabledAfterAnEdit(string menuName, object command)
            {
                isEdited = false;
                var menu = (MenuItem)view.FindName(menuName);
                menu.IsSubmenuOpen = true;
                var item = menu.Items.OfType<MenuItem>().First(x => x.Command == command);
                Assert.That(item.IsEnabled, Is.False, "precondition: nothing to save or undo yet");
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => isEdited = true);

                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                menu.IsSubmenuOpen = false;
                return item.IsEnabled;
            }
        }
    }
}
