using AssetEditor.ViewModels;
using Editors.BmdEditor;
using Editors.CscEditor;
using Editors.MusicProjectEditor;
using Editors.VfxEditor;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.Services;

namespace E2EVerification
{
    // File > New File: the kinds of file the editors can make, each started in a tab of its own
    [Apartment(ApartmentState.STA)]
    public class NewFileMenuItemsTests
    {
        static IEnumerable<EditorId> EditorsThatStartAnUnsavedFile() => [BmdEditorPlugin.BmdEditor, CscEditorPlugin.CscEditor, MusicProjectEditorPlugin.MusicProjectEditor, VfxEditorPlugin.VfxEditor];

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
            Assert.That(editorManager.GetAllEditors().Cast<ISaveAsEditor>().Select(x => (x.HasUnsavedChanges, x.CanSaveAs)), Is.EqualTo(new[] { (true, true), (true, true) }));
        }
    }
}
