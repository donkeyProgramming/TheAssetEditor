using System.IO;
using System.Text;
using AssetEditor.Services;
using Editors.Shared.Core;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Shared.Core.Settings;
using Shared.Core.ToolCreation;
using Shared.Ui.Editors.TextEditor;
using Test.TestingUtility.Shared;
using Editors.AnimationMeta;

namespace Test.AnimationMeta
{
    // When another program changes a file that is open in an editor, an editor without unsaved changes reloads it
    // without asking, and one with unsaved changes asks first.
    public class ReloadingEditorsOfChangedFilesTests
    {
        string _dir = null!;
        AssetEditorTestRunner _runner = null!;
        EditorManager _editors = null!;
        int _asked;
        bool _answer;

        [SetUp]
        public void Setup()
        {
            _dir = Path.Combine(Path.GetTempPath(), "ReloadChangedFiles_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_dir, "project", "db"));
            File.WriteAllText(Path.Combine(_dir, "project", "db", "a.xml"), "<a>one</a>");
            File.WriteAllText(Path.Combine(_dir, "project", "db", "b.xml"), "<b>one</b>");

            _runner = new AssetEditorTestRunner([new AnimationMetaPlugin()]);
            _runner.CreateCaContainer(); // packs and projects are refused, with a message box, until game packs are loaded
            _editors = (EditorManager)_runner.ServiceProvider.GetRequiredService<IEditorManager>();
            _asked = 0;
            _editors.AskToReloadChangedFile = (_, _) => { _asked++; return _answer; };
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var container in _runner.PackFileService.GetAllPackfileContainers().ToList())
                if (container is IDisposable disposable)
                    disposable.Dispose();
            Directory.Delete(_dir, true);
        }

        // No watcher: the tests raise the change themselves, so they don't depend on its timing
        IPackFileContainer LoadFolderProject()
        {
            var container = new SystemFolderContainer(Path.Combine(_dir, "project"), new FileSystemAccess());
            _runner.PackFileService.AddContainer(container, true);
            return container;
        }

        TextEditorViewModel<DefaultTextConverter> Open(string path) =>
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute<TextEditorViewModel<DefaultTextConverter>>(_runner.PackFileService.FindFile(path)!, SharedEditorsPlugin.TextEditor);

        void ChangeOnDisk(IPackFileContainer container, string path, string text)
        {
            var file = _runner.PackFileService.FindFile(path, container)!;
            var absolutePath = Path.Combine(container.SystemFilePath!, path);
            File.WriteAllText(absolutePath, text);
            file.DataSource = new FileSystemSource(absolutePath);
            _runner.ServiceProvider.GetRequiredService<IGlobalEventHub>().PublishGlobalEvent(new PackFileContainerFilesChangedOnDiskEvent(container, [file]));
        }

        [Test]
        public void TextEditor_TracksUnsavedChanges()
        {
            LoadFolderProject();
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
            var container = LoadFolderProject();
            var other = Open(@"db\b.xml");
            var editor = Open(@"db\a.xml");
            var index = _editors.CurrentEditorsList.IndexOf(editor);

            ChangeOnDisk(container, @"db\a.xml", "<a>two</a>");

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
            var container = LoadFolderProject();
            var editor = Open(@"db\a.xml");
            var index = _editors.CurrentEditorsList.IndexOf(editor);
            editor.Text = "<a>typed in AE</a>";
            _answer = answer;

            ChangeOnDisk(container, @"db\a.xml", "<a>two</a>");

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

        // A pack opened directly is reloaded as a whole after another program (RPFM) saves it, so only the editors
        // whose own file changed reload
        [Test]
        public void PackReload_ReloadsOnlyEditorsWhoseFileChanged()
        {
            var packPath = Path.Combine(_dir, "mod.pack");
            WritePack(packPath, "<a>one</a>", "<b>one</b>");
            _runner.LoadPackFile(packPath, false);
            var pack = _runner.PackFileService.GetAllPackfileContainers().Single(x => x.SystemFilePath == packPath);
            var a = Open(@"db\a.xml");
            var b = Open(@"db\b.xml");

            WritePack(packPath, "<a>two</a>", "<b>one</b>");
            _runner.PackFileService.ReloadPackContainer(pack);

            Assert.That(_asked, Is.EqualTo(0));
            Assert.That(_editors.CurrentEditorsList, Does.Not.Contain(a));
            Assert.That(_editors.CurrentEditorsList.OfType<TextEditorViewModel<DefaultTextConverter>>().Select(x => x.Text), Is.EquivalentTo(new[] { "<a>two</a>", "<b>one</b>" }));
            Assert.That(_editors.CurrentEditorsList, Does.Contain(b), "b.xml didn't change");
        }

        // Writes the pack the way another program would: a separate container saved over the path
        void WritePack(string path, string a, string b)
        {
            var pfs = _runner.PackFileService;
            var writer = pfs.CreateNewPackFileContainer("writer", PackFileVersion.PFH5, PackFileCAType.MOD, false);
            pfs.AddFilesToPack(writer, [
                new NewPackFileEntry("db", new PackFile("a.xml", new MemorySource(Encoding.UTF8.GetBytes(a)))),
                new NewPackFileEntry("db", new PackFile("b.xml", new MemorySource(Encoding.UTF8.GetBytes(b))))]);
            pfs.SavePackContainer(writer, path, false, GameInformationDatabase.GetGameById(GameTypeEnum.Warhammer3));
            pfs.UnloadPackContainer(writer);
        }
    }
}
