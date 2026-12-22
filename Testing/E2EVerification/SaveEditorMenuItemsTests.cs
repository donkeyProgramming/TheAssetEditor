using AssetEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.PackFiles.Events;
using Shared.Core.Services;

namespace E2EVerification
{
    public class SaveEditorMenuItemsTests
    {
        class SaveableEditor : ISaveEditor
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
            public bool CanSaveAs { get; set; } = true;
            public int SavesAs { get; private set; }
            public bool SaveAs()
            {
                SavesAs++;
                HasUnsavedChanges = false;
                return true;
            }
        }

        class Viewer : IEditor
        {
            public string DisplayName { get; set; } = "a.twui.xml";
            public void Close() { }
        }

        static EditorSaveService Tabs(AppTestRunner runner, params IEditor[] tabs)
        {
            var editorManager = new Mock<IEditorManager>();
            editorManager.Setup(x => x.GetAllEditors()).Returns(tabs.ToList());
            editorManager.Setup(x => x.GetCurrentEditor()).Returns(tabs.LastOrDefault());
            return ActivatorUtilities.CreateInstance<EditorSaveService>(runner.ServiceProvider.CreateScope().ServiceProvider, editorManager.Object);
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
            runner.CreateOutputPack();
            var editor = new SaveableEditor();
            var menuBar = FileMenu(runner, Tabs(runner, editor));

            // The underscore is doubled so WPF doesn't take it as the access key
            Assert.That(menuBar.SaveCurrentEditorLabel, Is.EqualTo("Save \"karl__franz.wsmodel\""));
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
            runner.CreateOutputPack();
            foreach (var tabs in new[] { Tabs(runner), Tabs(runner, new Viewer()) })
            {
                var menuBar = FileMenu(runner, tabs);

                Assert.That(menuBar.SaveCurrentEditorLabel, Is.EqualTo("Save"));
                Assert.That(menuBar.SaveCurrentEditorCommand.CanExecute(null), Is.False);
            }
        }

        [Test]
        public void File_menu_Save_As_names_the_selected_tab_and_needs_no_unsaved_changes()
        {
            using var runner = new AppTestRunner();
            runner.CreateOutputPack();
            var editor = new SaveAsEditor();
            var menuBar = FileMenu(runner, Tabs(runner, editor));

            Assert.That(menuBar.SaveCurrentEditorAsLabel, Is.EqualTo("Save \"karl__franz.wsmodel\" As"));
            Assert.That(menuBar.SaveCurrentEditorAsCommand.CanExecute(null), Is.True);

            menuBar.SaveCurrentEditorAsCommand.Execute(null);
            Assert.That((editor.SavesAs, editor.Saves), Is.EqualTo((1, 0)));
        }

        [Test]
        public void File_menu_says_plain_Save_As_greyed_out_without_a_tab_that_has_Save_As()
        {
            using var runner = new AppTestRunner();
            runner.CreateOutputPack();
            foreach (var tabs in new[] { Tabs(runner), Tabs(runner, new Viewer()), Tabs(runner, new SaveableEditor { HasUnsavedChanges = true }) })
            {
                var menuBar = FileMenu(runner, tabs);

                Assert.That(menuBar.SaveCurrentEditorAsLabel, Is.EqualTo("Save As"));
                Assert.That(menuBar.SaveCurrentEditorAsCommand.CanExecute(null), Is.False);
            }
        }

        [Test]
        public void Save_As_is_greyed_out_in_both_menus_until_the_tab_has_something_open()
        {
            using var runner = new AppTestRunner();
            runner.CreateOutputPack();
            var editor = new SaveAsEditor { CanSaveAs = false };
            var tabs = Tabs(runner, editor);
            var menuBar = FileMenu(runner, tabs);
            var main = ActivatorUtilities.CreateInstance<MainViewModel>(runner.ServiceProvider.CreateScope().ServiceProvider, tabs);

            Assert.That((menuBar.SaveCurrentEditorAsCommand.CanExecute(null), main.SaveEditorAsCommand.CanExecute(editor)), Is.EqualTo((false, false)));

            editor.CanSaveAs = true;
            Assert.That((menuBar.SaveCurrentEditorAsCommand.CanExecute(null), main.SaveEditorAsCommand.CanExecute(editor)), Is.EqualTo((true, true)));
        }

        [Test]
        public void Without_an_active_project_or_pack_both_menus_are_greyed_out_and_say_why()
        {
            using var runner = new AppTestRunner();
            var editor = new SaveAsEditor { HasUnsavedChanges = true };
            var tabs = Tabs(runner, editor);
            var menuBar = FileMenu(runner, tabs);
            var scope = runner.ServiceProvider.CreateScope();
            var main = ActivatorUtilities.CreateInstance<MainViewModel>(scope.ServiceProvider, tabs);
            var changedProperties = new List<string?>();
            main.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);

            Assert.That((menuBar.SaveCurrentEditorLabel, menuBar.SaveCurrentEditorAsLabel), Is.EqualTo(("Save \"karl__franz.wsmodel\"", "Save \"karl__franz.wsmodel\" As")));
            Assert.That((menuBar.SaveCurrentEditorCommand.CanExecute(null), menuBar.SaveCurrentEditorAsCommand.CanExecute(null)), Is.EqualTo((false, false)));
            Assert.That((main.SaveEditorCommand.CanExecute(editor), main.SaveEditorAsCommand.CanExecute(editor)), Is.EqualTo((false, false)));
            Assert.That(main.NoActiveProjectOrPackToolTip, Is.EqualTo("There is no active project or pack to save to."));

            // This window's scope isn't one the app passes global events on to
            var pack = runner.CreateOutputPack();
            scope.ServiceProvider.GetRequiredService<IEventHub>().Publish(new PackFileContainerSetAsMainEditableEvent(pack));

            Assert.That((menuBar.SaveCurrentEditorCommand.CanExecute(null), menuBar.SaveCurrentEditorAsCommand.CanExecute(null)), Is.EqualTo((true, true)));
            Assert.That((main.SaveEditorCommand.CanExecute(editor), main.SaveEditorAsCommand.CanExecute(editor)), Is.EqualTo((true, true)));
            Assert.That(main.NoActiveProjectOrPackToolTip, Is.Null);
            Assert.That(changedProperties, Does.Contain(nameof(MainViewModel.NoActiveProjectOrPackToolTip)));
        }

        [Test]
        public void Tab_menu_Save_As_saves_the_tab_it_was_opened_on_if_it_has_Save_As()
        {
            using var runner = new AppTestRunner();
            runner.CreateOutputPack();
            var clicked = new SaveAsEditor();
            var selected = new SaveAsEditor();
            var scope = runner.ServiceProvider.CreateScope();
            var main = ActivatorUtilities.CreateInstance<MainViewModel>(scope.ServiceProvider, Tabs(runner, clicked, selected));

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
            runner.CreateOutputPack();
            var clicked = new SaveableEditor();
            var selected = new SaveableEditor { HasUnsavedChanges = true };
            var scope = runner.ServiceProvider.CreateScope();
            var main = ActivatorUtilities.CreateInstance<MainViewModel>(scope.ServiceProvider, Tabs(runner, clicked, selected));

            Assert.That(main.SaveEditorCommand.CanExecute(clicked), Is.False);
            Assert.That(main.SaveEditorCommand.CanExecute(new Viewer()), Is.False);

            clicked.HasUnsavedChanges = true;
            Assert.That(main.SaveEditorCommand.CanExecute(clicked), Is.True);

            main.SaveEditorCommand.Execute(clicked);
            Assert.That((clicked.Saves, selected.Saves), Is.EqualTo((1, 0)));
        }
    }
}
