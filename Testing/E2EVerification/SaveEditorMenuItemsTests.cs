using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace E2EVerification
{
    // File > Save "{tab}" and Save "{tab}" As, and the tab's context menu Save and Save As: what they say, when they are
    // greyed out and what they save
    public class SaveEditorMenuItemsTests
    {
        class SaveableEditor : IEditorInterface, ISaveableEditor
        {
            public string DisplayName { get; set; } = "karl_franz.wsmodel";
            public bool HasUnsavedChanges { get; set; }
            public int Saves { get; private set; }
            public bool Save()
            {
                Saves++;
                HasUnsavedChanges = false;
                return true;
            }
            public void Close() { }
        }

        class SaveAsEditor : SaveableEditor, ISaveAsEditor
        {
            public int SavesAs { get; private set; }
            public bool SaveAs()
            {
                SavesAs++;
                HasUnsavedChanges = false;
                return true;
            }
        }

        class Viewer : IEditorInterface
        {
            public string DisplayName { get; set; } = "a.twui.xml";
            public void Close() { }
        }

        static EditorSaveService Tabs(params IEditorInterface[] tabs)
        {
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetAllEditors()).Returns(tabs.ToList());
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(tabs.Length - 1);
            return new EditorSaveService(editorManager.Object);
        }

        static MenuBarViewModel FileMenu(AppTestRunner runner, EditorSaveService editorSaveService)
        {
            runner.ServiceProvider.GetRequiredService<LocalizationManager>().LoadLanguage("en");
            var scope = runner.ServiceProvider.CreateScope();
            var menuBar = ActivatorUtilities.CreateInstance<MenuBarViewModel>(scope.ServiceProvider, editorSaveService);
            menuBar.UpdateSaveItems();
            return menuBar;
        }

        [Test]
        public void File_menu_names_the_selected_tab_and_is_greyed_out_until_it_has_unsaved_changes()
        {
            using var runner = new AppTestRunner();
            var editor = new SaveableEditor();
            var menuBar = FileMenu(runner, Tabs(editor));

            // The underscore is doubled so WPF doesn't take it as the access key
            Assert.That(menuBar.SaveCurrentEditorHeader, Is.EqualTo("Save \"karl__franz.wsmodel\""));
            Assert.That(menuBar.SaveCurrentEditorCommand.CanExecute(null), Is.False);

            editor.HasUnsavedChanges = true;
            menuBar.UpdateSaveItems();
            Assert.That(menuBar.SaveCurrentEditorCommand.CanExecute(null), Is.True);

            menuBar.SaveCurrentEditorCommand.Execute(null);
            Assert.That(editor.Saves, Is.EqualTo(1));
        }

        [Test]
        public void File_menu_says_plain_Save_greyed_out_without_a_tab_that_can_be_saved()
        {
            using var runner = new AppTestRunner();
            foreach (var tabs in new[] { Tabs(), Tabs(new Viewer()) })
            {
                var menuBar = FileMenu(runner, tabs);

                Assert.That(menuBar.SaveCurrentEditorHeader, Is.EqualTo("Save"));
                Assert.That(menuBar.SaveCurrentEditorCommand.CanExecute(null), Is.False);
            }
        }

        [Test]
        public void File_menu_Save_As_names_the_selected_tab_and_needs_no_unsaved_changes()
        {
            using var runner = new AppTestRunner();
            var editor = new SaveAsEditor();
            var menuBar = FileMenu(runner, Tabs(editor));

            Assert.That(menuBar.SaveCurrentEditorAsHeader, Is.EqualTo("Save \"karl__franz.wsmodel\" As"));
            Assert.That(menuBar.SaveCurrentEditorAsCommand.CanExecute(null), Is.True);

            menuBar.SaveCurrentEditorAsCommand.Execute(null);
            Assert.That((editor.SavesAs, editor.Saves), Is.EqualTo((1, 0)));
        }

        [Test]
        public void File_menu_says_plain_Save_As_greyed_out_without_a_tab_that_has_Save_As()
        {
            using var runner = new AppTestRunner();
            foreach (var tabs in new[] { Tabs(), Tabs(new Viewer()), Tabs(new SaveableEditor { HasUnsavedChanges = true }) })
            {
                var menuBar = FileMenu(runner, tabs);

                Assert.That(menuBar.SaveCurrentEditorAsHeader, Is.EqualTo("Save As"));
                Assert.That(menuBar.SaveCurrentEditorAsCommand.CanExecute(null), Is.False);
            }
        }

        [Test]
        public void Tab_menu_Save_As_saves_the_tab_it_was_opened_on_if_it_has_Save_As()
        {
            using var runner = new AppTestRunner();
            var clicked = new SaveAsEditor();
            var selected = new SaveAsEditor();
            var scope = runner.ServiceProvider.CreateScope();
            var main = ActivatorUtilities.CreateInstance<MainViewModel>(scope.ServiceProvider, Tabs(clicked, selected));

            Assert.That(main.SaveEditorAsCommand.CanExecute(clicked), Is.True);
            Assert.That(main.SaveEditorAsCommand.CanExecute(new SaveableEditor()), Is.False);
            Assert.That(main.SaveEditorAsCommand.CanExecute(new Viewer()), Is.False);

            main.SaveEditorAsCommand.Execute(clicked);
            Assert.That((clicked.SavesAs, selected.SavesAs), Is.EqualTo((1, 0)));
        }

        [Test]
        public void Tab_menu_saves_the_tab_it_was_opened_on_once_it_has_unsaved_changes()
        {
            using var runner = new AppTestRunner();
            var clicked = new SaveableEditor();
            var selected = new SaveableEditor { HasUnsavedChanges = true };
            var scope = runner.ServiceProvider.CreateScope();
            var main = ActivatorUtilities.CreateInstance<MainViewModel>(scope.ServiceProvider, Tabs(clicked, selected));

            Assert.That(main.SaveEditorCommand.CanExecute(clicked), Is.False);
            Assert.That(main.SaveEditorCommand.CanExecute(new Viewer()), Is.False);

            clicked.HasUnsavedChanges = true;
            Assert.That(main.SaveEditorCommand.CanExecute(clicked), Is.True);

            main.SaveEditorCommand.Execute(clicked);
            Assert.That((clicked.Saves, selected.Saves), Is.EqualTo((1, 0)));
        }
    }
}
