using System.Text;
using AssetEditor.ViewModels;
using Editors.BmdEditor;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace E2EVerification
{
    // File > Open File, in the real editors
    [Apartment(ApartmentState.STA)]
    public class OpenFileMenuItemTests
    {
        [Test]
        public void Opens_the_file_in_its_editor_and_next_time_switches_to_its_tab()
        {
            using var runner = new AppTestRunner();
            runner.CreateCaContainer();
            var file = Add(runner, "a.txt");
            using var scope = runner.ServiceProvider.CreateScope();
            var menuBar = scope.ServiceProvider.GetRequiredService<MenuBarViewModel>();
            var editorManager = runner.ServiceProvider.GetRequiredService<IEditorManager>();

            menuBar.OpenFileCommand.Execute(null);
            var opened = editorManager.GetCurrentEditor();
            Assert.That((opened as IFileEditor)?.CurrentFile, Is.SameAs(file));

            editorManager.Create(BmdEditorPlugin.BmdEditor);
            menuBar.OpenFileCommand.Execute(null);

            Assert.That(editorManager.GetCurrentEditor(), Is.SameAs(opened));
            Assert.That(editorManager.GetAllEditors(), Has.Count.EqualTo(2));
        }

        [TestCase("en", "No editor can open text\\a.unknown", "Can't open file")]
        [TestCase("cn", "没有编辑器可以打开 text\\a.unknown", "无法打开文件")]
        [TestCase("fr", "No editor can open text\\a.unknown", "Can't open file")]
        public void Says_so_when_no_editor_can_open_the_file(string language, string message, string title)
        {
            using var runner = new AppTestRunner();
            runner.ServiceProvider.GetRequiredService<LocalizationManager>().LoadLanguage(language);
            runner.CreateCaContainer();
            Add(runner, "a.unknown");
            using var scope = runner.ServiceProvider.CreateScope();

            scope.ServiceProvider.GetRequiredService<MenuBarViewModel>().OpenFileCommand.Execute(null);

            runner.Dialogs.Verify(x => x.ShowDialogBox(message, title), Times.Once);
            Assert.That(runner.ServiceProvider.GetRequiredService<IEditorManager>().GetAllEditors(), Is.Empty);
        }

        // Adds a file to the active pack and chooses it in the browse dialog
        static PackFile Add(AppTestRunner runner, string name)
        {
            var file = PackFile.CreateFromBytes(name, Encoding.UTF8.GetBytes("Hello"));
            runner.PackFileService.AddFilesToPack(runner.CreateOutputPack(), [new NewPackFileEntry("text", file)]);
            runner.PackFileDialogs.Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>())).Returns(new BrowseDialogResultFile(true, file));
            return file;
        }
    }
}
