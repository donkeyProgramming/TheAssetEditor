using Editors.Audio;
using Editors.Audio.AudioEditor.Core;
using Editors.Audio.AudioEditor.Presentation;
using Editors.Audio.AudioEditor.Presentation.NewAudioProject;
using Editors.Audio.Shared.AudioProject.Models;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace Test.Audio
{
    // New and Load ask before they drop the open project's edits, and New before it replaces a project in the pack
    [Apartment(ApartmentState.STA)]
    internal class AudioEditorUnsavedChangesTests
    {
        const string ProjectPath = @"audio\audio_projects\mine.aproj";

        AssetEditorTestRunner _runner = null!;
        IPackFileContainer _mod = null!;
        AudioEditorViewModel _editor = null!;
        IAudioEditorStateService _state = null!;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new AudioEditorPlugin()]);
            _runner.CreateCaContainer();
            _mod = _runner.CreateEmptyPackFile("mod", true);
            _editor = (AudioEditorViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(AudioEditorPlugin.AudioEditor);
            _state = _runner.GetRequiredServiceInCurrentEditorScope<IAudioEditorStateService>();
        }

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        void Answer(ShowMessageBoxResult answer) => _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(answer);

        [Test]
        public void Load_WithUnsavedEdits_AsksFirst()
        {
            var project = AudioProjectFile.CreateNew("english(uk)", "open");
            _state.StoreAudioProject(project);
            Assert.That(_editor.HasUnsavedChanges, Is.True);

            Answer(ShowMessageBoxResult.Cancel);
            _editor.LoadAudioProject();

            _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            Assert.That(_state.AudioProject, Is.SameAs(project));
        }

        [Test]
        public void New_OntoAnExistingProject_AsksBeforeReplacingIt()
        {
            _runner.PackFileService.AddFilesToPack(_mod, [new NewPackFileEntry(@"audio\audio_projects", PackFile.CreateFromBytes("mine.aproj", [1, 2, 3]))]);
            Answer(ShowMessageBoxResult.Cancel);

            var dialog = _runner.GetRequiredServiceInCurrentEditorScope<NewAudioProjectViewModel>();
            dialog.AudioProjectFileName = "mine";
            var closed = false;
            dialog.SetCloseAction(() => closed = true);
            dialog.CreateAudioProject();

            Assert.That(_mod.FindFile(ProjectPath)!.DataSource.ReadData(), Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(_state.AudioProject, Is.Null);
            Assert.That(closed, Is.False, "the dialog stays open for another name");
        }

        [Test]
        public void New_UnderANewName_CreatesAndOpensIt()
        {
            var dialog = _runner.GetRequiredServiceInCurrentEditorScope<NewAudioProjectViewModel>();
            dialog.AudioProjectFileName = "mine";
            dialog.CreateAudioProject();

            _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            Assert.That(_mod.FindFile(ProjectPath), Is.Not.Null);
            Assert.That(_state.AudioProjectFileName, Is.EqualTo("mine.aproj"));
            Assert.That(_editor.HasUnsavedChanges, Is.False);
        }
    }
}
