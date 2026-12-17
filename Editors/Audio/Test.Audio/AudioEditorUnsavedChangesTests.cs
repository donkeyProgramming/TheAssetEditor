using Editors.Audio;
using Editors.Audio.AudioEditor.Core;
using Editors.Audio.AudioEditor.Presentation;
using Editors.Audio.AudioEditor.Presentation.NewAudioProject;
using Editors.Audio.Shared.AudioProject.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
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
            Assert.That(dialog.IsCreated, Is.False);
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
            Assert.That(dialog.IsCreated, Is.True);
        }

        PackFile CreateProject()
        {
            var dialog = _runner.GetRequiredServiceInCurrentEditorScope<NewAudioProjectViewModel>();
            dialog.AudioProjectFileName = "mine";
            dialog.CreateAudioProject();
            return _mod.FindFile(ProjectPath)!;
        }

        [Test]
        public void Save_AfterTheProjectWasRenamed_WritesToItsNewPath()
        {
            var file = CreateProject();
            _runner.PackFileService.RenameFile(_mod, file, "yours.aproj");
            _runner.PackFileService.MoveFile(_mod, file, "moved");

            Assert.That(_editor.Save(), Is.True);

            Assert.That(_mod.FindFile(ProjectPath), Is.Null);
            Assert.That(_mod.FindFile(@"moved\yours.aproj"), Is.SameAs(file));
            Assert.That(_state.AudioProjectFileName, Is.EqualTo("yours.aproj"));
            Assert.That(_state.AudioProject.SoundBanks.Select(x => x.Name), Has.All.EndsWith("_yours"));
        }

        [Test]
        public void TheTab_ShowsTheProjectsName()
        {
            CreateProject();

            Assert.That(_editor.DisplayName, Is.EqualTo("mine.aproj"));
        }

        [Test]
        public void ClosingThePackOfTheOpenProject_AsksFirst_AndClosesTheEditor()
        {
            CreateProject();
            var editors = _runner.ServiceProvider.GetRequiredService<IEditorManager>();

            Answer(ShowMessageBoxResult.Cancel);
            _runner.PackFileService.UnloadPackContainer(_mod);
            Assert.That(editors.GetAllEditors(), Does.Contain(_editor));

            Answer(ShowMessageBoxResult.OK);
            _runner.PackFileService.UnloadPackContainer(_mod);
            Assert.That(editors.GetAllEditors(), Does.Not.Contain(_editor));
        }

        [Test]
        public void AProjectChangedOnDisk_IsLoadedAgain()
        {
            var file = CreateProject();
            var editors = _runner.ServiceProvider.GetRequiredService<IEditorManager>();

            _runner.ServiceProvider.GetRequiredService<IGlobalEventHub>().PublishGlobalEvent(new PackFileContainerFilesChangedOnDiskEvent(_mod, [file]));

            Assert.That(editors.GetAllEditors(), Has.Count.EqualTo(1));
            var reloaded = (AudioEditorViewModel)editors.GetAllEditors()[0];
            Assert.That(reloaded, Is.Not.SameAs(_editor));
            Assert.That(reloaded.CurrentFile, Is.SameAs(file));
            Assert.That(reloaded.IsAudioProjectLoaded, Is.True);
            _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void OpeningAProjectFile_LoadsIt_AndNextTimeSwitchesToItsTab()
        {
            var file = CreateProject();
            var editors = _runner.ServiceProvider.GetRequiredService<IEditorManager>();
            editors.CloseEditor(_editor);

            var opened = (AudioEditorViewModel)editors.CreateFromFile(file, AudioEditorPlugin.AudioEditor);
            var state = _runner.ScopeRepository.GetRequiredService<IAudioEditorStateService>(opened);
            Assert.That(opened.IsAudioProjectLoaded, Is.True);
            Assert.That(opened.HasUnsavedChanges, Is.False);
            Assert.That(state.AudioProjectFilePath, Is.EqualTo(ProjectPath));

            editors.Create(AudioEditorPlugin.AudioEditor);
            Assert.That(editors.CreateFromFile(file, AudioEditorPlugin.AudioEditor), Is.SameAs(opened));
            Assert.That(editors.GetCurrentEditor(), Is.SameAs(opened));
        }

        [TestCase("broken.aproj")]
        [TestCase("my project.aproj", Description = "The SoundBanks are named after the project, so it can't have spaces")]
        public void OpeningAProjectFileThatCantBeLoaded_Fails_AndLeavesNoTab(string name)
        {
            var file = PackFile.CreateFromBytes(name, [1, 2, 3]);
            _runner.PackFileService.AddFilesToPack(_mod, [new NewPackFileEntry(@"audio\audio_projects", file)]);
            var editors = _runner.ServiceProvider.GetRequiredService<IEditorManager>();

            Assert.That(() => editors.CreateFromFile(file, AudioEditorPlugin.AudioEditor), Throws.InvalidOperationException);

            Assert.That(editors.GetAllEditors(), Is.EqualTo(new[] { _editor }));
        }
    }
}
