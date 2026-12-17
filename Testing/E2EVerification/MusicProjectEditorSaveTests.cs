using Editors.MusicProjectEditor;
using Editors.MusicProjectEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Editors;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;

namespace E2EVerification
{
    [Apartment(ApartmentState.STA)]
    public class MusicProjectEditorSaveTests
    {
        AppTestRunner _runner = null!;
        IPackFileContainer _mod = null!;
        MusicProjectEditorViewModel _editor = null!;

        [SetUp]
        public void Setup()
        {
            _runner = new AppTestRunner();
            _runner.CreateCaContainer();
            _mod = _runner.CreateOutputPack();

            _runner.ServiceProvider.GetRequiredService<EditorNewFileService>().NewFile(MusicProjectEditorPlugin.MusicProjectEditor);
            _editor = (MusicProjectEditorViewModel)_runner.ServiceProvider.GetRequiredService<IEditorManager>().GetCurrentEditor()!;
        }

        [TearDown]
        public void Teardown() => _runner.Dispose();

        [Test]
        public void A_new_project_asks_where_to_save_once()
        {
            AnswerSaveDialogWith(@"audio\audio_projects\mine.mproj");

            Assert.That(_editor.Save(), Is.True);
            Assert.That(_editor.Save(), Is.True);

            Assert.That(_editor.CurrentFile, Is.SameAs(_runner.PackFileService.FindFile(@"audio\audio_projects\mine.mproj", _mod)));
            Assert.That(_editor.DisplayName, Is.EqualTo("mine.mproj"));
            Assert.That(_editor.HasUnsavedChanges, Is.False);
            _runner.PackFileDialogs.Verify(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()), Times.Once);
        }

        [Test]
        public void Cancelling_the_save_leaves_the_project_unsaved()
        {
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(false, null, null));

            Assert.That(_editor.Save(), Is.False);
            Assert.That(_editor.HasUnsavedChanges, Is.True);
            Assert.That(_editor.CurrentFile, Is.Null);
        }

        [Test]
        public void Saving_a_renamed_project_writes_the_renamed_file()
        {
            AnswerSaveDialogWith(@"audio\audio_projects\mine.mproj");
            _editor.Save();

            _runner.PackFileService.RenameFile(_mod, _editor.CurrentFile, "renamed.mproj");
            Assert.That(_editor.Save(), Is.True);

            Assert.That(_editor.DisplayName, Is.EqualTo("renamed.mproj"));
            Assert.That(_runner.PackFileService.FindFile(@"audio\audio_projects\renamed.mproj", _mod), Is.Not.Null);
            Assert.That(_runner.PackFileService.FindFile(@"audio\audio_projects\mine.mproj", _mod), Is.Null);
        }

        [Test]
        public void New_asks_before_losing_unsaved_changes()
        {
            AnswerSaveDialogWith(@"audio\audio_projects\mine.mproj");
            _editor.Save();
            var file = _editor.CurrentFile;

            Assert.That(_editor.NewFile(), Is.True);
            Assert.That(_editor.CurrentFile, Is.Null, "the new project isn't the old one's file");
            _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never, "nothing was unsaved");

            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.Cancel);
            _editor.LoadFile(file);
            _editor.NewFile();
            Assert.That(_editor.NewFile(), Is.False);
            _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void A_new_tab_opens_no_project()
        {
            AnswerSaveDialogWith(@"audio\audio_projects\music.mproj");
            _editor.Save();

            var tab = (MusicProjectEditorViewModel)_runner.ServiceProvider.GetRequiredService<IEditorManager>().Create(MusicProjectEditorPlugin.MusicProjectEditor);

            Assert.That(tab.IsProjectLoaded, Is.False);
            Assert.That(tab.CurrentFile, Is.Null);
        }

        [Test]
        public void Build_stops_when_the_save_is_cancelled()
        {
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(false, null, null));

            _editor.BuildCommand.Execute(null);

            _runner.PackFileDialogs.Verify(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()), Times.Once);
            _runner.Dialogs.Verify(x => x.ShowExceptionWindow(It.IsAny<Exception>(), It.IsAny<string>()), Times.Never);
            Assert.That(_mod.GetFileCount(), Is.Zero);
        }

        void AnswerSaveDialogWith(string path) =>
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, path));
    }
}
