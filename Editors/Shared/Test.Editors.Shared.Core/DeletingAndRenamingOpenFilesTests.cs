using System.Text;
using AssetEditor.Hosting;
using Editors.Shared.Core;
using Editors.Shared.Core.Editors.TextEditor;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.History;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace Test.Editors.Shared.Core
{
    // What happens to an open editor when its file is deleted, moved or renamed, and when the pack of a file that is
    // already gone is closed
    public class DeletingAndRenamingOpenFilesTests
    {
        AssetEditorTestRunner _runner = null!;
        EditorManager _editors = null!;
        IPackFileContainer _pack = null!;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new SharedEditorsPlugin()]); // only the Text Editor
            _runner.CreateCaContainer(); // packs are refused, with a message box, until game packs are loaded
            _editors = (EditorManager)_runner.ServiceProvider.GetRequiredService<IEditorManager>();
            _pack = _runner.CreateEmptyPackFile("mod", true);
            _runner.PackFileService.AddFilesToPack(_pack, [
                new NewPackFileEntry("db", new PackFile("a.xml", Source("<a>one</a>"))),
                new NewPackFileEntry("db_other", new PackFile("b.xml", Source("<b>one</b>")))]);
        }

        static MemorySource Source(string text) => new(Encoding.UTF8.GetBytes(text));
        PackFile File(string path) => _runner.PackFileService.FindFile(path, _pack)!;

        TextEditorViewModel<DefaultTextConverter> Open(string path) =>
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute<TextEditorViewModel<DefaultTextConverter>>(File(path), SharedEditorsPlugin.TextEditor);

        [Test]
        public void DeletingAFile_ClosesItsEditorOnly()
        {
            var other = Open(@"db_other\b.xml");
            Open(@"db\a.xml");

            _runner.PackFileService.DeleteFile(_pack, File(@"db\a.xml"));

            Assert.That(_editors.CurrentEditorsList, Is.EqualTo(new[] { other }));
        }

        // "db" is also how the other folder's name starts
        [Test]
        public void DeletingAFolder_ClosesTheEditorsOfItsFiles()
        {
            var other = Open(@"db_other\b.xml");
            Open(@"db\a.xml");

            _runner.PackFileService.DeleteFolder(_pack, "db");

            Assert.That(_editors.CurrentEditorsList, Is.EqualTo(new[] { other }));
        }

        [Test]
        public void DeletingAFile_KeepsAnEditorWithUnsavedChanges_UntilItsPackCloses()
        {
            var editor = Open(@"db\a.xml");
            editor.Text = "<a>typed</a>";

            _runner.PackFileService.DeleteFile(_pack, File(@"db\a.xml"));
            Assert.That(_editors.CurrentEditorsList, Does.Contain(editor), "it may hold the only copy");

            var asked = 0;
            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(() => { asked++; return ShowMessageBoxResult.OK; });
            _runner.PackFileService.UnloadPackContainer(_pack);

            Assert.That(asked, Is.EqualTo(1));
            Assert.That(_editors.CurrentEditorsList, Is.Empty);
        }

        [Test]
        public void UndoingADelete_GivesAnEditorWithUnsavedChangesItsFileBack()
        {
            var history = _runner.ServiceProvider.GetRequiredService<FileExplorerHistory>();
            var editor = Open(@"db\a.xml");
            editor.Text = "<a>typed</a>";
            using (history.Record("delete"))
                _runner.PackFileService.DeleteFile(_pack, File(@"db\a.xml"));

            history.Undo();

            Assert.That(_editors.CurrentEditorsList, Is.EqualTo(new[] { editor }));
            Assert.That(editor.CurrentFile, Is.SameAs(File(@"db\a.xml")));
            Assert.That(editor.Text, Is.EqualTo("<a>typed</a>"));
        }

        [Test]
        public void UndoingAndRedoingAReplacedFile_ReloadsItsEditor()
        {
            var history = _runner.ServiceProvider.GetRequiredService<FileExplorerHistory>();
            Open(@"db\a.xml");
            string Shown() => ((TextEditorViewModel<DefaultTextConverter>)_editors.CurrentEditorsList.Single()).Text;

            using (history.Record("import"))
                _runner.PackFileService.AddFilesToPack(_pack, [new NewPackFileEntry("db", new PackFile("a.xml", Source("<a>two</a>")))]);
            Assert.That(Shown(), Is.EqualTo("<a>two</a>"));

            history.Undo();
            Assert.That(Shown(), Is.EqualTo("<a>one</a>"));

            history.Redo();
            Assert.That(Shown(), Is.EqualTo("<a>two</a>"));
        }

        // Some programs save by deleting the file and writing it again
        [Test]
        public void AFileRemovedByAnotherProgram_KeepsItsEditor()
        {
            var editor = Open(@"db\a.xml");

            _runner.ServiceProvider.GetRequiredService<IGlobalEventHub>()
                .PublishGlobalEvent(new PackFileContainerFilesRemovedEvent(_pack, [File(@"db\a.xml")], [@"db\a.xml"], FileRemovalReason.RemovedOnDisk));

            Assert.That(_editors.CurrentEditorsList, Does.Contain(editor));
        }

        [Test]
        public void MovingAFile_KeepsItsEditor()
        {
            var editor = Open(@"db\a.xml");

            _runner.PackFileService.MoveFile(_pack, File(@"db\a.xml"), "db_other");

            Assert.That(_editors.CurrentEditorsList, Does.Contain(editor));
            Assert.That(editor.CurrentFile, Is.SameAs(File(@"db_other\a.xml")));
        }

        [Test]
        public void RenamingAFile_RenamesItsTab()
        {
            var editor = Open(@"db\a.xml");
            var other = Open(@"db_other\b.xml");

            _runner.PackFileService.RenameFile(_pack, File(@"db\a.xml"), "renamed.xml");

            Assert.That(editor.DisplayName, Is.EqualTo("renamed.xml"));
            Assert.That(other.DisplayName, Is.EqualTo("b.xml"));
        }
    }
}
