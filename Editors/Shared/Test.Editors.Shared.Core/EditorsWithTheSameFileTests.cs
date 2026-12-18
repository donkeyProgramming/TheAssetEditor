using System.Text;
using AssetEditor.Hosting;
using Editors.Shared.Core;
using Editors.Shared.Core.Editors.TextEditor;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace Test.Editors.Shared.Core
{
    public class EditorsWithTheSameFileTests
    {
        private const string Path = @"db\a.xml";

        private AssetEditorTestRunner _runner = null!;
        private EditorManager _editors = null!;
        private EditorSaveService _saveService = null!;
        private IPackFileContainer _project = null!;
        private int _asked;
        private bool _answer;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new SharedEditorsPlugin()]);
            _runner.CreateCaContainer();
            _editors = (EditorManager)_runner.ServiceProvider.GetRequiredService<IEditorManager>();
            _saveService = _runner.ServiceProvider.CreateScope().ServiceProvider.GetRequiredService<EditorSaveService>();
            _asked = 0;
            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(() => { _asked++; return _answer ? ShowMessageBoxResult.OK : ShowMessageBoxResult.Cancel; });
        }

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        private PackFile AddFile(IPackFileContainer container, string text)
        {
            var file = new PackFile("a.xml", new MemorySource(Encoding.UTF8.GetBytes(text)));
            _runner.PackFileService.AddFilesToPack(container, [new NewPackFileEntry("db", file)]);
            return file;
        }

        private void CreateProject() => _project = _runner.CreateEmptyPackFile("project", true);

        private TextEditorViewModel<DefaultTextConverter> Open(PackFile file) =>
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute<TextEditorViewModel<DefaultTextConverter>>(file, SharedEditorsPlugin.TextEditor);

        // A tab of another editor for the same file, as a .wsmodel can be open in Kitbash and the Text Editor
        private TextEditorViewModel<DefaultTextConverter> OpenAgain(PackFile file) =>
            (TextEditorViewModel<DefaultTextConverter>)_editors.Create(SharedEditorsPlugin.TextEditor, x => ((IFileEditor)x).LoadFile(file));

        private string TextInTab(int index) => ((TextEditorViewModel<DefaultTextConverter>)_editors.CurrentEditorsList[index]).Text;

        private string SavedText => Encoding.UTF8.GetString(_runner.PackFileService.FindFile(Path, _project)!.DataSource.ReadData());

        [Test]
        public void Saving_reloads_another_tab_with_the_file_and_not_the_saved_one()
        {
            CreateProject();
            var file = AddFile(_project, "<a>one</a>");
            OpenAgain(file);
            var saved = OpenAgain(file);
            saved.Text = "<a>two</a>";

            Assert.That(_saveService.Save(saved), Is.True);

            Assert.That(TextInTab(0), Is.EqualTo("<a>two</a>"));
            Assert.That(_editors.CurrentEditorsList[1], Is.SameAs(saved));
            Assert.That(_asked, Is.Zero);
        }

        [TestCase(true, "<a>two</a>")]
        [TestCase(false, "<a>typed</a>")]
        public void Another_tab_with_unsaved_changes_asks_before_it_reloads(bool reload, string expectedText)
        {
            CreateProject();
            var file = AddFile(_project, "<a>one</a>");
            OpenAgain(file).Text = "<a>typed</a>";
            var saved = OpenAgain(file);
            saved.Text = "<a>two</a>";
            _answer = reload;

            _saveService.Save(saved);

            Assert.That(_asked, Is.EqualTo(1));
            Assert.That(TextInTab(0), Is.EqualTo(expectedText));
        }

        [Test]
        public void Save_All_doesnt_save_a_tab_that_was_reloaded_on_the_way()
        {
            CreateProject();
            var file = AddFile(_project, "<a>one</a>");
            OpenAgain(file).Text = "<a>first</a>";
            OpenAgain(file).Text = "<a>second</a>";
            _answer = true;

            _saveService.SaveAllEditors();

            Assert.That(SavedText, Is.EqualTo("<a>first</a>"));
            Assert.That((TextInTab(0), TextInTab(1)), Is.EqualTo(("<a>first</a>", "<a>first</a>")));
        }

        [TestCase(true, "<a>from the other pack</a>")]
        [TestCase(false, "<a>project</a>")]
        public void Saving_another_packs_version_asks_before_it_overwrites_the_projects(bool overwrite, string expectedText)
        {
            var otherFile = AddFile(_runner.CreateEmptyPackFile("other", false), "<a>other</a>");
            CreateProject();
            AddFile(_project, "<a>project</a>");
            var editor = Open(otherFile);
            editor.Text = "<a>from the other pack</a>";
            _answer = overwrite;

            Assert.That(_saveService.Save(editor), Is.EqualTo(overwrite));

            Assert.That(_asked, Is.EqualTo(1));
            Assert.That(SavedText, Is.EqualTo(expectedText));
        }

        [Test]
        public void Saving_another_packs_version_doesnt_ask_when_the_project_has_none()
        {
            var otherFile = AddFile(_runner.CreateEmptyPackFile("other", false), "<a>other</a>");
            CreateProject();
            var editor = Open(otherFile);
            editor.Text = "<a>new</a>";

            Assert.That(_saveService.Save(editor), Is.True);
            editor.Text = "<a>newer</a>";
            Assert.That(_saveService.Save(editor), Is.True);

            Assert.That(_asked, Is.Zero, "nor the second time: the tab has the project's copy open now");
            Assert.That(SavedText, Is.EqualTo("<a>newer</a>"));
        }
    }
}
