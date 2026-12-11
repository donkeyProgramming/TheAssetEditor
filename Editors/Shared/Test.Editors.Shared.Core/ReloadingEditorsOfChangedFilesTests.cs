using System.Text;
using AssetEditor.Hosting;
using Editors.Shared.Core;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Editors.Shared.Core.Editors.TextEditor;
using Test.TestingUtility.Shared;

namespace Test.Editors.Shared.Core
{
    // When another program changes a file that is open in an editor, an editor without unsaved changes reloads it
    // without asking, and one with unsaved changes asks first.
    //
    // Nothing here touches the disk. The containers watch the disk and raise the events (covered in Shared.CoreTest);
    // these tests change a file's content the way a reload does, by giving the same PackFile a new data source, and
    // raise the event themselves
    public class ReloadingEditorsOfChangedFilesTests
    {
        AssetEditorTestRunner _runner = null!;
        EditorManager _editors = null!;
        int _asked;
        bool _answer;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new SharedEditorsPlugin()]); // only the Text Editor
            _runner.CreateCaContainer(); // packs and projects are refused, with a message box, until game packs are loaded
            _editors = (EditorManager)_runner.ServiceProvider.GetRequiredService<IEditorManager>();
            _asked = 0;
            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(() => { _asked++; return _answer ? ShowMessageBoxResult.OK : ShowMessageBoxResult.Cancel; });
        }

        // systemFilePath: a pack opened from a file, which is reloaded as a whole; null: a container whose files are
        // reported one by one, like a folder project
        IPackFileContainer AddContainer(string? systemFilePath)
        {
            var container = systemFilePath == null
                ? _runner.CreateEmptyPackFile("mod", false)
                : InMemoryPack.AddAsIfOpenedFrom(_runner.PackFileService, "mod", systemFilePath);
            _runner.PackFileService.AddFilesToPack(container, [
                new NewPackFileEntry("db", new PackFile("a.xml", Source("<a>one</a>"))),
                new NewPackFileEntry("db", new PackFile("b.xml", Source("<b>one</b>")))]);
            return container;
        }

        static MemorySource Source(string text) => new(Encoding.UTF8.GetBytes(text));

        TextEditorViewModel<DefaultTextConverter> Open(string path) =>
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute<TextEditorViewModel<DefaultTextConverter>>(_runner.PackFileService.FindFile(path)!, SharedEditorsPlugin.TextEditor);

        PackFile SetContent(IPackFileContainer container, string path, string text)
        {
            var file = _runner.PackFileService.FindFile(path, container)!;
            file.DataSource = Source(text);
            return file;
        }

        void ChangeFile(IPackFileContainer container, string path, string text) =>
            Publish(new PackFileContainerFilesChangedOnDiskEvent(container, [SetContent(container, path, text)]));

        void Publish<T>(T e) => _runner.ServiceProvider.GetRequiredService<IGlobalEventHub>().PublishGlobalEvent(e);

        [Test]
        public void TextEditor_TracksUnsavedChanges()
        {
            AddContainer(null);
            var editor = Open(@"db\a.xml");
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.Text = "<a>typed</a>";
            Assert.That(editor.HasUnsavedChanges, Is.True);

            editor.Text = "<a>one</a>";
            Assert.That(editor.HasUnsavedChanges, Is.False, "typing it back is no change");
        }

        [Test]
        public void EditorWithoutUnsavedChanges_ReloadsWithoutAsking()
        {
            var container = AddContainer(null);
            var other = Open(@"db\b.xml");
            var editor = Open(@"db\a.xml");
            var index = _editors.CurrentEditorsList.IndexOf(editor);

            ChangeFile(container, @"db\a.xml", "<a>two</a>");

            Assert.That(_asked, Is.EqualTo(0));
            var reloaded = _editors.CurrentEditorsList[index] as TextEditorViewModel<DefaultTextConverter>;
            Assert.That(reloaded, Is.Not.Null.And.Not.SameAs(editor), "a new editor in the same tab");
            Assert.That(reloaded!.Text, Is.EqualTo("<a>two</a>"));
            Assert.That(reloaded.CurrentFile, Is.SameAs(editor.CurrentFile));
            Assert.That(_editors.SelectedEditorIndex, Is.EqualTo(index), "the reloaded tab stays selected");
            Assert.That(_editors.CurrentEditorsList, Does.Contain(other), "editors of other files are left alone");
            Assert.That(_editors.CurrentEditorsList, Does.Not.Contain(editor));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EditorWithUnsavedChanges_AsksFirst(bool answer)
        {
            var container = AddContainer(null);
            var editor = Open(@"db\a.xml");
            var index = _editors.CurrentEditorsList.IndexOf(editor);
            editor.Text = "<a>typed in AE</a>";
            _answer = answer;

            ChangeFile(container, @"db\a.xml", "<a>two</a>");

            Assert.That(_asked, Is.EqualTo(1));
            var current = (TextEditorViewModel<DefaultTextConverter>)_editors.CurrentEditorsList[index];
            if (answer)
            {
                Assert.That(current, Is.Not.SameAs(editor));
                Assert.That(current.Text, Is.EqualTo("<a>two</a>"));
            }
            else
            {
                Assert.That(current, Is.SameAs(editor));
                Assert.That(current.Text, Is.EqualTo("<a>typed in AE</a>"));
            }
        }

        // A pack opened directly is reloaded as a whole after another program (RPFM) saves it: every file gets a new
        // data source, changed or not, so only the editors whose file's content changed reload
        [Test]
        public void PackReload_ReloadsOnlyEditorsWhoseFileChanged()
        {
            var pack = AddContainer(@"C:\not-on-disk\mod.pack");
            var a = Open(@"db\a.xml");
            var b = Open(@"db\b.xml");

            SetContent(pack, @"db\a.xml", "<a>two</a>");
            SetContent(pack, @"db\b.xml", "<b>one</b>");
            Publish(new PackFileContainerReloadedEvent(pack, []));

            Assert.That(_asked, Is.EqualTo(0));
            Assert.That(_editors.CurrentEditorsList, Does.Not.Contain(a));
            Assert.That(_editors.CurrentEditorsList.OfType<TextEditorViewModel<DefaultTextConverter>>().Select(x => x.Text), Is.EquivalentTo(new[] { "<a>two</a>", "<b>one</b>" }));
            Assert.That(_editors.CurrentEditorsList, Does.Contain(b), "b.xml didn't change");
        }
    }
}
