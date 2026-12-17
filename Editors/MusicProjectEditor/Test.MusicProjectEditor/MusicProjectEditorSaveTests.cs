using Editors.MusicProjectEditor;
using Editors.MusicProjectEditor.MusicProject;
using Editors.MusicProjectEditor.ViewModels;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.PackFiles.Models;
using Test.TestingUtility.Shared;

namespace Test.MusicProjectEditor
{
    [Apartment(ApartmentState.STA)]
    internal class MusicProjectEditorSaveTests
    {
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
            _editor.NewCommand.Execute(null);
            Assert.That(_editor.Save(), Is.True);
            var file = _mod.FindFile(MusicAudioProjectService.ProjectFilePath)!;
            Assert.That(file, Is.Not.Null);

            _runner.PackFileService.RenameFile(_mod, file, "renamed" + MusicAudioProjectService.FileExtension);
            _runner.PackFileService.MoveFile(_mod, file, "moved");

            Assert.That(_editor.Save(), Is.True);

            var newPath = @"moved\renamed" + MusicAudioProjectService.FileExtension;
            Assert.That(_mod.FindFile(MusicAudioProjectService.ProjectFilePath), Is.Null);
            Assert.That(_mod.FindFile(newPath), Is.SameAs(file));
            Assert.That(_editor.DisplayName, Is.EqualTo("renamed" + MusicAudioProjectService.FileExtension));
            Assert.That(_editor.FilePathText, Is.EqualTo(newPath));
        }
    }
}
