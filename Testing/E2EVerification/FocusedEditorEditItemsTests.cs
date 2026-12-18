using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using AssetEditor.ViewModels;
using AssetEditor.Views;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;

namespace E2EVerification
{
    // Edit menu items that only one editor has
    public class FocusedEditorEditItemsTests
    {
        [Test]
        public void Only_the_focused_editors_items_are_given()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var runs = 0;
            var command = new RelayCommand(() => runs++);
            var editor = new Mock<IEditMenuEditor>();
            editor.SetupGet(x => x.EditMenuItems).Returns([new EditMenuItem("MenuBar.Edit.PasteLastEditedBones", command)]);
            IEditor? selected = editor.Object;
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(() => selected);
            var focus = new EditFocus(editorManager.Object);
            using var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, focus);

            var item = menuBar.GetFocusedEditorEditItems().Single();
            item.Command!.Execute(null);
            Assert.That(runs, Is.EqualTo(1));

            focus.Area = EditArea.FileExplorer;
            Assert.That(menuBar.GetFocusedEditorEditItems(), Is.Empty, "the File Explorer has focus");

            focus.Area = EditArea.Editor;
            selected = new Mock<IEditor>().Object;
            Assert.That(menuBar.GetFocusedEditorEditItems(), Is.Empty, "another editor");
            selected = null;
            Assert.That(menuBar.GetFocusedEditorEditItems(), Is.Empty, "no tab");
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void Clicking_an_item_in_the_menu_runs_it_and_closing_the_menu_removes_it()
        {
            using var runner = new AppTestRunner();
            using var scope = runner.ServiceProvider.CreateScope();
            var runs = 0;
            var canRun = true;
            var editor = new Mock<IEditMenuEditor>();
            editor.SetupGet(x => x.EditMenuItems).Returns(() => [new EditMenuItem("MenuBar.Edit.PasteLastEditedBones", new RelayCommand(() => runs++, () => canRun))]);
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(editor.Object);
            using var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, new EditFocus(editorManager.Object));
            var main = scope.ServiceProvider.GetRequiredService<MainViewModel>();
            main.MenuBar = menuBar;

            var view = new MenuBarView { DataContext = main };
            var window = new Window { Content = view, Width = 600, Height = 100, Left = -5000, Top = -5000, ShowInTaskbar = false, ShowActivated = false };
            window.Show();
            try
            {
                var menu = (MenuItem)view.FindName("EditMenu");
                var delete = (MenuItem)view.FindName("DeleteItem");
                var before = menu.Items.Cast<object>().ToList();

                for (var opened = 1; opened <= 2; opened++)
                {
                    SetOpen(menu, true);
                    var index = menu.Items.IndexOf(delete);
                    Assert.That(menu.Items[index + 1], Is.TypeOf<Separator>());
                    Assert.That(menu.Items, Has.Count.EqualTo(before.Count + 2));
                    var item = (MenuItem)menu.Items[index + 2];
                    Assert.That(item.IsEnabled, Is.True);

                    ((IInvokeProvider)new MenuItemAutomationPeer(item).GetPattern(PatternInterface.Invoke)).Invoke();
                    Settle();
                    Assert.That(runs, Is.EqualTo(opened));

                    SetOpen(menu, false);
                    Assert.That(menu.Items, Is.EqualTo(before));
                }

                canRun = false;
                SetOpen(menu, true);
                Assert.That(((MenuItem)menu.Items[menu.Items.IndexOf(delete) + 2]).IsEnabled, Is.False);
            }
            finally
            {
                window.Close();
            }

            static void SetOpen(MenuItem menu, bool isOpen)
            {
                menu.IsSubmenuOpen = isOpen;
                Settle();
            }

            static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
    }
}
