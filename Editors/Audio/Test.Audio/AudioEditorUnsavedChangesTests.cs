using Editors.Audio;
using Editors.Audio.AudioEditor.Core;
using Editors.Audio.AudioEditor.Presentation;
using Editors.Audio.AudioEditor.Presentation.NewAudioProject;
using Editors.Audio.Shared.AudioProject.Models;
using Editors.Audio.Shared.GameInformation.Warhammer3;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Shared.GameFormats.Wwise.Enums;
using Test.TestingUtility.Shared;

namespace Test.Audio
{
    // New asks before it replaces a project in the pack; saving follows the project's file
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

        void AnswerSaveDialogWith(string path) =>
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, path));

        [Test]
        public void Save_WithNoProjectOpen_DoesNothing()
        {
            Assert.That(_editor.Save(), Is.False);
            Assert.That(_editor.SaveAs(), Is.False);
            _runner.PackFileDialogs.VerifyNoOtherCalls();
        }

        [Test]
        public void SaveAs_NamesTheSoundBanksAfterTheNewFile_AndKeepsTheFirstOne()
        {
            CreateProject();
            var before = _mod.FindFile(ProjectPath)!.DataSource.ReadData();
            AnswerSaveDialogWith(@"audio\audio_projects\copy.aproj");

            Assert.That(_editor.CanSaveAs, Is.True);
            Assert.That(_editor.SaveAs(), Is.True);

            var copy = _mod.FindFile(@"audio\audio_projects\copy.aproj");
            Assert.That(_editor.CurrentFile, Is.SameAs(copy));
            Assert.That(_editor.DisplayName, Is.EqualTo("copy.aproj"));
            Assert.That(_editor.HasUnsavedChanges, Is.False);
            Assert.That(_editor.CanUndo, Is.False, "saving under another name isn't an edit");
            Assert.That(_state.AudioProjectFilePath, Is.EqualTo(@"audio\audio_projects\copy.aproj"));
            Assert.That(_state.AudioProject.SoundBanks.Select(x => x.Name), Has.All.EndsWith("_copy"));
            Assert.That(_mod.FindFile(ProjectPath)!.DataSource.ReadData(), Is.EqualTo(before));
        }

        [Test]
        public void SaveAs_UnderANameWithSpaces_SavesNothing()
        {
            CreateProject();
            AnswerSaveDialogWith(@"audio\audio_projects\my copy.aproj");

            Assert.That(_editor.SaveAs(), Is.False);

            _runner.Dialogs.Verify(x => x.ShowDialogBox("AudioEditor.SpaceInProjectName", It.IsAny<string>()), Times.Once);
            Assert.That(_mod.FindFile(@"audio\audio_projects\my copy.aproj"), Is.Null);
            Assert.That(_editor.DisplayName, Is.EqualTo("mine.aproj"));
        }

        [Test]
        public void Undo_AfterSavingUnderAnotherName_KeepsTheSoundBanksOfTheNewName()
        {
            CreateProject();
            AddActionEvent(10, "Play_first");
            AddActionEvent(11, "Play_second");
            var soundBanks = _state.AudioProject.SoundBanks.Count;

            AnswerSaveDialogWith(@"audio\audio_projects\copy.aproj");
            Assert.That(_editor.SaveAs(), Is.True);
            _editor.Undo();

            Assert.That(ActionEventNames(), Is.EqualTo(new[] { "Play_first" }));
            Assert.That(_state.AudioProject.SoundBanks, Has.Count.EqualTo(soundBanks));
            Assert.That(_state.AudioProject.SoundBanks.Select(x => x.Name), Has.All.EndsWith("_copy"));
            Assert.That(_editor.HasUnsavedChanges, Is.True);

            _editor.Redo();
            Assert.That(ActionEventNames(), Is.EqualTo(new[] { "Play_first", "Play_second" }));
            Assert.That(_editor.HasUnsavedChanges, Is.False);
        }

        IEnumerable<string> ActionEventNames() => _state.AudioProject.SoundBanks.SelectMany(x => x.ActionEvents).Select(x => x.Name);

        void AddActionEvent(uint id, string name)
        {
            var soundBank = _state.AudioProject.SoundBanks.First(x => Wh3ActionEventInformation.Contains(x.GameSoundBank));
            var actionEventType = Wh3ActionEventInformation.GetSoundBankActionEventTypes(soundBank.GameSoundBank).First();
            soundBank.ActionEvents.Add(new ActionEvent(id, name, [Editors.Audio.Shared.AudioProject.Models.Action.CreatePlay(id + 100, AkBkHircType.Sound, 2, 3)], actionEventType));
            _editor.MaybeEdited();
        }

        [Test]
        public void Undo_AfterTheProjectWasRenamed_KeepsTheSoundBanksOfTheNewName()
        {
            var file = CreateProject();
            AddActionEvent(10, "Play_first");
            AddActionEvent(11, "Play_second");
            var soundBanks = _state.AudioProject.SoundBanks.Count;

            _runner.PackFileService.RenameFile(_mod, file, "yours.aproj");
            Assert.That(_editor.Save(), Is.True);
            _editor.Undo();

            Assert.That(ActionEventNames(), Is.EqualTo(new[] { "Play_first" }));
            Assert.That(_state.AudioProject.SoundBanks, Has.Count.EqualTo(soundBanks));
            Assert.That(_state.AudioProject.SoundBanks.Select(x => x.Name), Has.All.EndsWith("_yours"));
        }

        [Test]
        public void Save_AfterARenameToANameWithSpaces_SavesNothing()
        {
            var file = CreateProject();
            _runner.PackFileService.RenameFile(_mod, file, "my project.aproj");
            AddActionEvent(10, "Play_first");
            var before = file.DataSource.ReadData();

            Assert.That(_editor.Save(), Is.False);

            _runner.Dialogs.Verify(x => x.ShowDialogBox("AudioEditor.SpaceInProjectName", It.IsAny<string>()), Times.Once);
            Assert.That(file.DataSource.ReadData(), Is.EqualTo(before));
            Assert.That(_editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void TheTab_ShowsTheProjectsName()
        {
            CreateProject();

            Assert.That(_editor.DisplayName, Is.EqualTo("mine.aproj"));
        }

        [Test]
        public void Compile_OverThePacksOwnCopy_AsksFirst()
        {
            var ownCopy = CreateProject();
            var before = ownCopy.DataSource.ReadData();
            var otherMod = _runner.CreateEmptyPackFile("other", false);
            var otherCopy = PackFile.CreateFromBytes("mine.aproj", [.. before, (byte)' ']);
            _runner.PackFileService.AddFilesToPack(otherMod, [new NewPackFileEntry(@"audio\audio_projects", otherCopy)]);
            _editor.LoadFile(otherCopy);
            Answer(ShowMessageBoxResult.Cancel);

            _editor.CompileAudioProject();

            _runner.Dialogs.Verify(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
            Assert.That(_editor.CurrentFile, Is.SameAs(otherCopy));
            Assert.That(_mod.GetFileCount(), Is.EqualTo(1), "nothing was compiled");
        }

        [Test]
        public void Compile_WithNoActivePackOrProject_SaysSo()
        {
            CreateProject();
            _runner.PackFileService.SetActiveContainer(null);

            _editor.CompileAudioProject();

            _runner.Dialogs.Verify(x => x.ShowDialogBox("Dialog.NoActivePackOrProject", It.IsAny<string>()), Times.Once);
            Assert.That(_mod.GetFileCount(), Is.EqualTo(1), "nothing was compiled");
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
