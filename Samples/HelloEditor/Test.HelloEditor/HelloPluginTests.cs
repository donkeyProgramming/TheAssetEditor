using System.Text;
using System.Windows.Controls;
using System.Windows.Interop;
using Editors.HelloEditor;
using Editors.HelloEditor.Panel;
using Editors.HelloEditor.SceneEditor;
using Editors.HelloEditor.TextEditor;
using Editors.Shared.Core;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs.PackFileTree;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;
using Test.TestingUtility.Shared;

namespace Test.HelloEditor
{
    // The runner boots core plus the Hello plugin, and the plugins it references (Editors.Shared.Core's, for
    // EditorHostBase). No other editor is loaded.
    public class HelloPluginTests
    {
        static AssetEditorTestRunner Boot() => new([new HelloPlugin()]);

        [Test]
        public void Registers_its_editors()
        {
            using var runner = Boot();
            var editors = runner.ServiceProvider.GetRequiredService<IEditorDatabase>().GetEditorInfos();

            var hello = editors.Where(x => x.Id == HelloPlugin.HelloTextEditor || x.Id == HelloPlugin.HelloSceneEditor).ToList();
            Assert.That(hello, Has.Count.EqualTo(2));
            Assert.That(hello.Select(x => x.EditorsMenuSection), Is.All.EqualTo(HelloPlugin.EditorsSection));
            // Compared with what SharedEditorsPlugin registers on its own, so adding an editor there doesn't break this
            using var sharedOnlyRunner = new AssetEditorTestRunner([new SharedEditorsPlugin()]);
            var sharedOnly = sharedOnlyRunner.ServiceProvider.GetRequiredService<IEditorDatabase>().GetEditorInfos();
            Assert.That(editors.Select(x => x.Id).Except([HelloPlugin.HelloTextEditor, HelloPlugin.HelloSceneEditor]),
                Is.EquivalentTo(sharedOnly.Select(x => x.Id)));
        }

        [Test]
        public void The_pack_tree_shows_its_icon_for_hello_files()
        {
            using var runner = Boot();
            var icons = runner.ServiceProvider.GetRequiredService<PackFileIconLookup>();

            // Loads Icons\hello.png from the plugin's DLL, so this also checks the pack:// URI
            var icon = icons.Find("greeting.hello");
            Assert.That(icon, Is.Not.Null);
            Assert.That(icon!.Width, Is.EqualTo(16));
            Assert.That(icons.Find("greeting.txt"), Is.Null);
        }

        [Test]
        public void The_pack_tree_shows_the_first_line_of_a_hello_file_as_its_tooltip()
        {
            using var runner = Boot();
            using var scope = runner.ServiceProvider.CreateScope();
            var tooltips = scope.ServiceProvider.GetRequiredService<PackFileTooltipService>();
            var file = PackFile.CreateFromBytes("greeting.hello", Encoding.UTF8.GetBytes("hi there\nsecond line"));

            Assert.That(tooltips.GetTooltip(@"hello\greeting.hello", () => file), Is.EqualTo("hi there"));
            Assert.That(tooltips.GetTooltip(@"hello\greeting.txt", () => file), Is.Null);
        }

        [Test]
        public void The_pack_trees_create_menu_makes_a_hello_file()
        {
            using var runner = Boot();
            var pack = runner.CreateOutputPack();
            runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("hello", PackFile.CreateFromBytes("old.hello", Encoding.UTF8.GetBytes("old")))]);
            runner.Dialogs.Setup(x => x.ShowTextInputDialog(It.IsAny<string>(), It.IsAny<string>())).Returns(new TextInputDialogResult(true, "greeting"));
            runner.ServiceProvider.GetRequiredService<LocalizationManager>().LoadLanguage("en");

            using var scope = runner.ServiceProvider.CreateScope();
            using var tree = scope.ServiceProvider.GetRequiredService<PackFileTreeViewFactory>().Create(ContextMenuType.MainApplication, showCaFiles: false, showFoldersOnly: false);
            var folder = tree.Files.Single(x => x.Owner == pack).Children.Single(x => x.Name == "hello");
            tree.SelectedItem = folder;

            var create = tree.ContextMenu.Single(x => x?.Name == "Create")!;
            var item = create.ContextMenu.Single(x => x?.Name == "Hello file")!;
            item.Command!.Execute(null);

            var made = runner.PackFileService.FindFile(@"hello\greeting.hello", pack);
            Assert.That(made, Is.Not.Null);
            Assert.That(Encoding.UTF8.GetString(made!.DataSource.ReadData()), Is.EqualTo("Hello!"));
        }

        [Test]
        public void Opens_a_hello_file_and_saves_the_edit()
        {
            using var runner = Boot();
            var pack = runner.CreateOutputPack();
            runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("hello", PackFile.CreateFromBytes("greeting.hello", Encoding.UTF8.GetBytes("hi there")))]);
            var file = runner.PackFileService.FindFile(@"hello\greeting.hello")!;

            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute<HelloTextViewModel>(file);
            Assert.That(editor.Text, Is.EqualTo("hi there"));
            Assert.That(editor.WordCount, Is.EqualTo(2));
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.Text = "hi there again";
            Assert.That(editor.HasUnsavedChanges, Is.True);
            Assert.That(editor.Save(), Is.True);

            var saved = runner.PackFileService.FindFile(@"hello\greeting.hello")!;
            Assert.That(Encoding.UTF8.GetString(saved.DataSource.ReadData()), Is.EqualTo("hi there again"));
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void A_file_that_cannot_be_read_leaves_the_open_one()
        {
            using var runner = Boot();
            var open = PackFile.CreateFromBytes("greeting.hello", Encoding.UTF8.GetBytes("hi there"));
            var editor = (HelloTextViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(HelloPlugin.HelloTextEditor);
            editor.LoadFile(open);
            var source = new Mock<IDataSource>();
            source.Setup(x => x.ReadData()).Throws<IOException>();

            Assert.Throws<IOException>(() => editor.LoadFile(new PackFile("other.hello", source.Object)));

            Assert.That((editor.CurrentFile, editor.DisplayName, editor.Text), Is.EqualTo((open, "greeting.hello", "hi there")));
        }

        [Test]
        public void Ctrl_S_with_no_editable_pack_says_so()
        {
            using var runner = Boot();
            var editor = (HelloTextViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(HelloPlugin.HelloTextEditor);
            editor.Text = "new file";

            editor.SaveCommand.Execute(null);

            runner.Dialogs.Verify(x => x.ShowDialogBox("Dialog.NoEditablePack", It.IsAny<string>()), Times.Once);
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void A_tab_from_the_tools_menu_asks_where_to_save()
        {
            using var runner = Boot();
            runner.CreateOutputPack();
            runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()))
                .Returns(new SaveDialogResult(true, null, @"hello\new.hello"));

            var editor = (HelloTextViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(HelloPlugin.HelloTextEditor);
            Assert.That(editor.CanSaveAs, Is.False, "nothing to save yet");
            editor.Text = "new file";
            Assert.That(editor.CanSaveAs, Is.True);

            Assert.That(editor.Save(), Is.True);
            Assert.That(runner.PackFileService.FindFile(@"hello\new.hello"), Is.Not.Null);
            Assert.That(editor.DisplayName, Is.EqualTo("new.hello"));
        }

        [Test]
        public void Save_As_makes_a_new_file_and_the_tab_works_on_it()
        {
            using var runner = Boot();
            var pack = runner.CreateOutputPack();
            runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("hello", PackFile.CreateFromBytes("greeting.hello", Encoding.UTF8.GetBytes("hi there")))]);
            runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()))
                .Returns(new SaveDialogResult(true, null, @"hello\copy.hello"));
            var editor = runner.CommandFactory.Create<OpenEditorCommand>().Execute<HelloTextViewModel>(runner.PackFileService.FindFile(@"hello\greeting.hello")!);
            editor.Text = "a copy";

            Assert.That(editor.SaveAs(), Is.True);

            string Content(string path) => Encoding.UTF8.GetString(runner.PackFileService.FindFile(path)!.DataSource.ReadData());
            Assert.That((Content(@"hello\greeting.hello"), Content(@"hello\copy.hello")), Is.EqualTo(("hi there", "a copy")));
            Assert.That((editor.DisplayName, editor.HasUnsavedChanges), Is.EqualTo(("copy.hello", false)));
        }

        [Test, Apartment(ApartmentState.STA)]
        public void The_Edit_menu_works_on_its_text()
        {
            using var runner = Boot();
            runner.ServiceProvider.GetRequiredService<HelloSettings>().Greeting = "hello";
            var file = PackFile.CreateFromBytes("greeting.hello", Encoding.UTF8.GetBytes("hi there"));
            var editor = (HelloTextViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(HelloPlugin.HelloTextEditor);
            editor.LoadFile(file);
            var insertGreeting = editor.EditMenuItems.Single().Command;
            Assert.That((editor.CanPaste, insertGreeting.CanExecute(null)), Is.EqualTo((false, false)), "there's no view yet");

            var view = new HelloTextView { DataContext = editor };
            var textBox = (TextBox)view.FindName("EditedText");
            // A text box only undoes in a window, which stays hidden
            using var window = new HwndSource(new HwndSourceParameters { WindowStyle = 0 }) { RootVisual = view };
            view.UpdateLayout();
            Assert.That(textBox.Text, Is.EqualTo("hi there"));
            Assert.That((editor.CanUndo, editor.CanRedo), Is.EqualTo((false, false)), "opening the file can't be undone");
            Assert.That((editor.CanCopy, editor.CanPaste, editor.CanDelete), Is.EqualTo((false, true, false)), "nothing is selected");

            textBox.Select(0, 2);
            Assert.That((editor.CanCopy, editor.CanDelete), Is.EqualTo((true, true)));
            editor.Delete();
            Assert.That(editor.Text, Is.EqualTo(" there"));

            insertGreeting.Execute(null);
            Assert.That(editor.Text, Is.EqualTo("hello there"));

            editor.Undo();
            Assert.That((editor.Text, editor.CanRedo), Is.EqualTo((" there", true)));
            editor.Redo();
            Assert.That(editor.Text, Is.EqualTo("hello there"));

            editor.LoadFile(file);
            Assert.That((textBox.Text, editor.CanUndo), Is.EqualTo(("hi there", false)), "loaded again");
        }

        [Test]
        public void The_3D_editor_gets_its_cube_and_drives_it()
        {
            using var runner = Boot();
            var editor = (HelloSceneViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(HelloPlugin.HelloSceneEditor);
            var game = (WpfGameMock)runner.ScopeRepository.GetRequiredService<IWpfGame>(editor);
            var cube = game.Components.OfType<HelloCubeComponent>().Single();

            editor.CubeSize = 3;

            Assert.That(cube.Size, Is.EqualTo(3));
        }

        // Each tab has its own scope, so its own component
        [Test]
        public void Each_3D_tab_has_its_own_cube()
        {
            using var runner = Boot();
            var open = runner.CommandFactory.Create<OpenEditorCommand>();
            var first = (HelloSceneViewModel)open.Execute(HelloPlugin.HelloSceneEditor);
            var second = (HelloSceneViewModel)open.Execute(HelloPlugin.HelloSceneEditor);

            first.CubeSize = 2;
            second.CubeSize = 4;

            Assert.That(runner.ScopeRepository.GetRequiredService<HelloCubeComponent>(first).Size, Is.EqualTo(2));
            Assert.That(runner.ScopeRepository.GetRequiredService<HelloCubeComponent>(second).Size, Is.EqualTo(4));
        }

        [Test]
        public void The_menu_item_shows_the_greeting_from_settings()
        {
            using var runner = Boot();
            runner.ServiceProvider.GetRequiredService<HelloSettings>().Greeting = "Hi from the test";

            var item = runner.ServiceProvider.GetRequiredService<MainMenuRegistry>().Get(HelloPlugin.Menu).Single(x => x.CommandType == typeof(HelloGreetingCommand));
            item.Execute(runner.CommandFactory);

            runner.Dialogs.Verify(x => x.ShowDialogBox("Hi from the test", It.IsAny<string>()), Times.Once);
        }

        [Test]
        public async Task Count_files_counts_every_loaded_pack_behind_the_progress_window()
        {
            using var runner = Boot();
            var pack = runner.CreateOutputPack();
            runner.PackFileService.AddFilesToPack(pack, [
                new NewPackFileEntry("hello", PackFile.CreateFromBytes("a.hello", [1])),
                new NewPackFileEntry("hello", PackFile.CreateFromBytes("b.hello", [1])),
                new NewPackFileEntry("hello", PackFile.CreateFromBytes("c.txt", [1])),
            ]);

            await runner.ServiceProvider.GetRequiredService<HelloCountFilesCommand>().ExecuteAsync();

            var run = runner.TaskRunner.Runs.Single();
            Assert.That(run.Result!.Status, Is.EqualTo(TaskRunStatus.Completed));
            Assert.That(run.Reports, Is.Not.Empty);
            runner.Dialogs.Verify(x => x.ShowDialogBox(It.Is<string>(text => text.Contains(".hello: 2") && text.Contains(".txt: 1")), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public async Task Count_files_shows_nothing_when_cancelled()
        {
            using var runner = Boot();
            runner.CreateOutputPack();
            runner.TaskRunner.CancelAfterReports = 0;

            await runner.ServiceProvider.GetRequiredService<HelloCountFilesCommand>().ExecuteAsync();

            Assert.That(runner.TaskRunner.Runs.Single().Result!.Status, Is.EqualTo(TaskRunStatus.Cancelled));
            runner.Dialogs.Verify(x => x.ShowDialogBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void Registers_its_panel()
        {
            using var runner = Boot();
            var panel = runner.ServiceProvider.GetRequiredService<PanelRegistry>().Panels.Single();

            Assert.That(panel.Id, Is.EqualTo(HelloPlugin.Panel));
            Assert.That(panel.ViewType, Is.EqualTo(typeof(HelloPanelView)));
            Assert.That(panel.ViewModelType, Is.EqualTo(typeof(HelloPanelViewModel)));
        }

        [Test]
        public void The_panel_shows_the_greeting_and_says_hello()
        {
            using var runner = Boot();
            runner.ServiceProvider.GetRequiredService<HelloSettings>().Greeting = "Hi from the panel";
            using var scope = runner.ServiceProvider.CreateScope();
            var panel = scope.ServiceProvider.GetRequiredService<HelloPanelViewModel>();

            Assert.That(panel.Greeting, Is.EqualTo("Hi from the panel"));
            panel.SayHelloCommand.Execute(null);
            runner.Dialogs.Verify(x => x.ShowDialogBox("Hi from the panel", It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void The_menu_item_has_its_shortcut()
        {
            using var runner = Boot();
            var registry = runner.ServiceProvider.GetRequiredService<MainMenuRegistry>();

            var shortcut = registry.GetShortcut(registry.Get(HelloPlugin.Menu).Single(x => x.CommandType == typeof(HelloGreetingCommand)));
            Assert.That(shortcut, Is.Not.Null);
            Assert.That(MainMenuShortcuts.Text(shortcut!), Is.EqualTo("Ctrl+Shift+H"));
        }

        // The host builds the views itself, so this is the only place a broken XAML file shows up before the app runs
        [Test, Apartment(ApartmentState.STA)]
        public void The_views_load()
        {
            using var runner = Boot();
            var open = runner.CommandFactory.Create<OpenEditorCommand>();

            Assert.DoesNotThrow(() => _ = new HelloTextView { DataContext = open.Execute(HelloPlugin.HelloTextEditor) });
            Assert.DoesNotThrow(() => _ = new HelloSceneView { DataContext = open.Execute(HelloPlugin.HelloSceneEditor) });
            Assert.DoesNotThrow(() => _ = new HelloSettingsView { DataContext = new HelloSettings() });
            using var scope = runner.ServiceProvider.CreateScope();
            Assert.DoesNotThrow(() => _ = new HelloPanelView { DataContext = scope.ServiceProvider.GetRequiredService<HelloPanelViewModel>() });
        }

        [Test]
        public void The_startup_task_runs()
        {
            using var runner = Boot();
            Assert.That(StartupTasks.RunAll(runner.ServiceProvider), Is.Empty);
        }
    }
}
