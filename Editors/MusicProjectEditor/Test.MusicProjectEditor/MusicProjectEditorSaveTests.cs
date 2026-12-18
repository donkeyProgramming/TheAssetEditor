using Editors.MusicProjectEditor;
using Editors.MusicProjectEditor.MusicProject;
using Editors.MusicProjectEditor.ViewModels;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Test.TestingUtility.Shared;

namespace Test.MusicProjectEditor
{
    [Apartment(ApartmentState.STA)]
    internal class MusicProjectEditorSaveTests
    {
        const string ProjectFilePath = @"audio\audio_projects\music" + MusicAudioProjectService.FileExtension;

        AssetEditorTestRunner _runner = null!;
        IPackFileContainer _mod = null!;
        MusicProjectEditorViewModel _editor = null!;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new MusicProjectEditorPlugin()]);
            _runner.CreateCaContainer();
            _mod = _runner.CreateEmptyPackFile("mod", true);
            _editor = (MusicProjectEditorViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(MusicProjectEditorPlugin.MusicProjectEditor);
        }

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        [Test]
        public void Save_AfterTheProjectWasRenamed_WritesToItsNewPath()
        {
            _editor.NewFile();
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, ProjectFilePath));
            Assert.That(_editor.Save(), Is.True);
            var file = _mod.FindFile(ProjectFilePath)!;
            Assert.That(file, Is.Not.Null);

            _runner.PackFileService.RenameFile(_mod, file, "renamed" + MusicAudioProjectService.FileExtension);
            _runner.PackFileService.MoveFile(_mod, file, "moved");

            Assert.That(_editor.Save(), Is.True);

            var newPath = @"moved\renamed" + MusicAudioProjectService.FileExtension;
            Assert.That(_mod.FindFile(ProjectFilePath), Is.Null);
            Assert.That(_mod.FindFile(newPath), Is.SameAs(file));
            Assert.That(_editor.DisplayName, Is.EqualTo("renamed" + MusicAudioProjectService.FileExtension));
            Assert.That(_editor.FilePathText, Is.EqualTo(newPath));
        }
    }
}
