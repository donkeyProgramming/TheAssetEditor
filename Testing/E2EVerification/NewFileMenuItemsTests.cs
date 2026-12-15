using System.Text.Json;
using AssetEditor.ViewModels;
using Editors.BmdEditor;
using Editors.CscEditor;
using Editors.MusicProjectEditor;
using Editors.MusicProjectEditor.MusicProject;
using Editors.MusicProjectEditor.ViewModels;
using Editors.VfxEditor;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace E2EVerification
{
    // File > New File: the kinds of file the editors can make, each started in a tab of its own
    [Apartment(ApartmentState.STA)]
    public class NewFileMenuItemsTests
    {
        static IEnumerable<EditorId> EditorsThatStartAnUnsavedFile() => [BmdEditorPlugin.BmdEditor, CscEditorPlugin.CscEditor, VfxEditorPlugin.VfxEditor];

        [Test]
        public void New_lists_the_kinds_of_file_by_name()
        {
            using var runner = new AppTestRunner();
            runner.ServiceProvider.GetRequiredService<LocalizationManager>().LoadLanguage("en");
            using var scope = runner.ServiceProvider.CreateScope();

            var items = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>().NewFileItems;

            Assert.That(items.Select(x => x.Header), Is.EqualTo(new[] { "Audio Project", "BMD Prefab", "Composite Scene", "Music Project", "VFX" }));
        }

        [TestCase("en")]
        [TestCase("cn")]
        [TestCase("fr")]
        public void Every_kind_of_file_has_a_name_in_the_language_files(string language)
        {
            using var runner = new AppTestRunner();
            var localization = runner.ServiceProvider.GetRequiredService<LocalizationManager>();
            localization.LoadLanguage(language);
            using var scope = runner.ServiceProvider.CreateScope();

            var keys = scope.ServiceProvider.GetRequiredService<EditorNewFileService>().Editors.Select(x => EditorNames.NewFileLanguageKey(x.Id));

            Assert.That(keys.Where(key => localization.Get(key) == key), Is.Empty);
        }

        [TestCaseSource(nameof(EditorsThatStartAnUnsavedFile))]
        public void Each_new_file_is_unsaved_and_opens_in_its_own_tab(EditorId editor)
        {
            using var runner = new AppTestRunner();
            runner.CreateCaContainer();
            using var scope = runner.ServiceProvider.CreateScope();
            var item = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>().NewFileItems.Single(x => x.Editor == editor);
            var editorManager = runner.ServiceProvider.GetRequiredService<IEditorManager>();

            item.Command.Execute(item.Editor);
            var first = editorManager.GetCurrentEditor();
            item.Command.Execute(item.Editor);
            var second = editorManager.GetCurrentEditor();

            Assert.That(editorManager.GetAllEditors(), Is.EqualTo(new[] { first, second }));
            Assert.That(editorManager.GetAllEditors().OfType<ISaveEditor>().Select(x => x.HasUnsavedChanges), Is.EqualTo(new[] { true, true }));
        }

        [TestCase(ShowMessageBoxResult.Cancel)]
        [TestCase(ShowMessageBoxResult.OK)]
        public void New_music_project_asks_first_when_the_pack_has_one(ShowMessageBoxResult answer)
        {
            using var runner = new AppTestRunner();
            runner.CreateCaContainer();
            var mod = runner.CreateOutputPack();
            AddMusicProject(runner, mod);
            runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), "New Music Project")).Returns(answer);
            using var scope = runner.ServiceProvider.CreateScope();
            var items = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>().NewFileItems;
            var editorManager = runner.ServiceProvider.GetRequiredService<IEditorManager>();
            var previous = editorManager.Create(BmdEditorPlugin.BmdEditor);
            editorManager.Create(VfxEditorPlugin.VfxEditor);
            editorManager.SetEditorAsCurrent(previous);

            var item = items.Single(x => x.Editor == MusicProjectEditorPlugin.MusicProjectEditor);
            item.Command.Execute(item.Editor);

            runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), "New Music Project"), Times.Once);
            if (answer == ShowMessageBoxResult.OK)
            {
                Assert.That(editorManager.GetAllEditors(), Has.Count.EqualTo(3));
                var editor = (MusicProjectEditorViewModel)editorManager.GetCurrentEditor()!;
                Assert.That(editor.HasUnsavedChanges, Is.True);
            }
            else
            {
                Assert.That(editorManager.GetAllEditors(), Has.Count.EqualTo(2));
                Assert.That(editorManager.GetCurrentEditor(), Is.SameAs(previous));
            }
        }

        static void AddMusicProject(AppTestRunner runner, IPackFileContainer pack)
        {
            using var scope = runner.ServiceProvider.CreateScope();
            var project = scope.ServiceProvider.GetRequiredService<IMusicAudioProjectService>().CreateNew();
            var path = MusicAudioProjectService.ProjectFilePath;
            var file = PackFile.CreateFromBytes(Path.GetFileName(path), JsonSerializer.SerializeToUtf8Bytes(project));
            runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry(Path.GetDirectoryName(path)!, file)]);
        }
    }
}
