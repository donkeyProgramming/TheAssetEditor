using System.Text;
using Editors.HelloEditor;
using Editors.HelloEditor.SceneEditor;
using Editors.HelloEditor.TextEditor;
using Editors.Shared.Core;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Plugins;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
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
            Assert.That(hello.Select(x => x.ToolsMenuSection), Is.All.EqualTo(HelloPlugin.ToolsSection));
            // Compared with what SharedEditorsPlugin registers on its own, so adding an editor there doesn't break this
            using var sharedOnlyRunner = new AssetEditorTestRunner([new SharedEditorsPlugin()]);
            var sharedOnly = sharedOnlyRunner.ServiceProvider.GetRequiredService<IEditorDatabase>().GetEditorInfos();
            Assert.That(editors.Select(x => x.Id).Except([HelloPlugin.HelloTextEditor, HelloPlugin.HelloSceneEditor]),
                Is.EquivalentTo(sharedOnly.Select(x => x.Id)));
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
        public void A_tab_from_the_tools_menu_asks_where_to_save()
        {
            using var runner = Boot();
            runner.CreateOutputPack();
            runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()))
                .Returns(new SaveDialogResult(true, null, @"hello\new.hello"));

            var editor = (HelloTextViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(HelloPlugin.HelloTextEditor);
            editor.Text = "new file";

            Assert.That(editor.Save(), Is.True);
            Assert.That(runner.PackFileService.FindFile(@"hello\new.hello"), Is.Not.Null);
            Assert.That(editor.DisplayName, Is.EqualTo("new.hello"));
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

        // The host builds the views itself, so this is the only place a broken XAML file shows up before the app runs
        [Test, Apartment(ApartmentState.STA)]
        public void The_views_load()
        {
            using var runner = Boot();
            var open = runner.CommandFactory.Create<OpenEditorCommand>();

            Assert.DoesNotThrow(() => _ = new HelloTextView { DataContext = open.Execute(HelloPlugin.HelloTextEditor) });
            Assert.DoesNotThrow(() => _ = new HelloSceneView { DataContext = open.Execute(HelloPlugin.HelloSceneEditor) });
            Assert.DoesNotThrow(() => _ = new HelloSettingsView { DataContext = new HelloSettings() });
        }

        [Test]
        public void The_startup_task_runs()
        {
            using var runner = Boot();
            Assert.That(StartupTasks.RunAll(runner.ServiceProvider), Is.Empty);
        }
    }
}
