using System.Data;
using Editors.Audio;
using Editors.Audio.AudioEditor.Core;
using Editors.Audio.AudioEditor.Core.AudioProjectMutation;
using Editors.Audio.AudioEditor.Presentation;
using Editors.Audio.AudioEditor.Presentation.AudioProjectViewer;
using Editors.Audio.AudioEditor.Presentation.NewAudioProject;
using Editors.Audio.Shared.AudioProject.Models;
using Editors.Audio.Shared.Storage;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Test.TestingUtility.Shared;

namespace Test.Audio
{
    // Copying, pasting and removing the rows in the Audio Project Viewer
    [Apartment(ApartmentState.STA)]
    internal class AudioProjectRowTests
    {
        const string FirstEvent = "campaign_vo_selected";
        const string SecondEvent = "campaign_vo_selected_first_time";
        const string StateGroupName = "VO_Actor";

        AssetEditorTestRunner _runner = null!;
        AudioEditorViewModel _editor = null!;
        IAudioEditorStateService _state = null!;

        AudioProjectViewerViewModel Viewer => _editor.AudioProjectViewerViewModel;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new AudioEditorPlugin()]);
            _runner.CreateCaContainer();
            _runner.CreateEmptyPackFile("mod", true);
            _editor = (AudioEditorViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(AudioEditorPlugin.AudioEditor);
            _state = _runner.GetRequiredServiceInCurrentEditorScope<IAudioEditorStateService>();

            var dialog = _runner.GetRequiredServiceInCurrentEditorScope<NewAudioProjectViewModel>();
            dialog.AudioProjectFileName = "mine";
            dialog.CreateAudioProject();

            var repository = _runner.GetRequiredServiceInCurrentEditorScope<IAudioRepository>();
            repository.StatesByStateGroup[StateGroupName] = ["franz", "gelt"];
            foreach (var dialogueEvent in new[] { FirstEvent, SecondEvent })
            {
                repository.StateGroupsByDialogueEvent[dialogueEvent] = [StateGroupName];
                repository.QualifiedStateGroupByStateGroupByDialogueEvent[dialogueEvent] = new() { [StateGroupName] = StateGroupName };
            }

            AddStatePath("franz");
            AddStatePath("gelt");
            _editor.MaybeEdited();
        }

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        void AddStatePath(string stateName)
        {
            var audioFile = new AudioFile(Guid.NewGuid(), (uint)stateName.Length, $"{stateName}.wav", $@"audio\{stateName}.wav");
            _runner.GetRequiredServiceInCurrentEditorScope<IDialogueEventService>().AddStatePath(FirstEvent, [audioFile], new HircSettings(), [new(StateGroupName, stateName)]);
        }

        void Select(AudioProjectTreeNodeType type, string? name = null) =>
            _editor.AudioProjectExplorerViewModel.SelectedNode = AllNodes(_editor.AudioProjectExplorerViewModel.AudioProjectTree).First(x => x.Type == type && (name == null || x.Name == name));

        static IEnumerable<AudioProjectTreeNode> AllNodes(IEnumerable<AudioProjectTreeNode> nodes) => nodes.SelectMany(x => AllNodes(x.Children).Prepend(x));

        void SelectRows(int count) => Viewer.SelectedRows = Viewer.Table.Rows.Cast<DataRow>().Take(count).ToList();

        IEnumerable<string> StatePaths(string dialogueEvent) => _state.AudioProject.GetDialogueEvent(dialogueEvent).StatePaths.Select(x => x.Nodes[0].State.Name);

        void CopyRows(int count)
        {
            Select(AudioProjectTreeNodeType.DialogueEvent, FirstEvent);
            SelectRows(count);
            Viewer.CopyRows();
        }

        [Test]
        public void Copied_rows_paste_into_another_dialogue_event()
        {
            CopyRows(2);
            Assert.That(Viewer.IsPasteEnabled, Is.False, "the rows are already in this one");

            Select(AudioProjectTreeNodeType.DialogueEvent, SecondEvent);
            Assert.That(Viewer.IsPasteEnabled, Is.True);
            Viewer.PasteRows();

            Assert.That(StatePaths(SecondEvent), Is.EqualTo(new[] { "franz", "gelt" }));
            Assert.That(StatePaths(FirstEvent), Is.EqualTo(new[] { "franz", "gelt" }));
            Assert.That(Viewer.Table.Rows, Has.Count.EqualTo(2));
        }

        [Test]
        public void Rows_removed_since_they_were_copied_cant_be_pasted()
        {
            CopyRows(1);
            Viewer.RemoveRow();

            Select(AudioProjectTreeNodeType.DialogueEvent, SecondEvent);

            Assert.That(Viewer.IsPasteEnabled, Is.False);
        }

        [Test]
        public void Rows_copy_and_paste_only_in_dialogue_events()
        {
            CopyRows(1);
            Select(AudioProjectTreeNodeType.DialogueEvent, SecondEvent);
            Assert.That(Viewer.IsPasteEnabled, Is.True);
            Select(AudioProjectTreeNodeType.SoundBank);
            Assert.That((Viewer.IsCopyEnabled, Viewer.IsPasteEnabled), Is.EqualTo((false, false)));

            Select(AudioProjectTreeNodeType.DialogueEvent, FirstEvent);
            SelectRows(1);
            Assert.That(Viewer.IsCopyEnabled, Is.True);
            Select(AudioProjectTreeNodeType.SoundBank);
            Assert.That((Viewer.IsCopyEnabled, Viewer.IsPasteEnabled), Is.EqualTo((false, false)));
        }

        [Test]
        public void Rows_copied_before_saving_under_another_name_can_still_be_pasted()
        {
            CopyRows(1);
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>())).Returns(new SaveDialogResult(true, null, @"audio\audio_projects\copy.aproj"));
            Assert.That(_editor.SaveAs(), Is.True);

            Select(AudioProjectTreeNodeType.DialogueEvent, SecondEvent);
            _editor.Paste();

            Assert.That(StatePaths(SecondEvent), Is.EqualTo(new[] { "franz" }));
        }

        [Test]
        public void The_edit_menu_copies_pastes_and_deletes_the_selected_rows()
        {
            Select(AudioProjectTreeNodeType.DialogueEvent, FirstEvent);
            Assert.That((_editor.CanCopy, _editor.CanPaste, _editor.CanDelete), Is.EqualTo((false, false, false)), "no row is selected");

            SelectRows(1);
            Assert.That((_editor.CanCopy, _editor.CanPaste, _editor.CanDelete), Is.EqualTo((true, false, true)));
            _editor.Copy();

            Select(AudioProjectTreeNodeType.DialogueEvent, SecondEvent);
            Assert.That((_editor.CanCopy, _editor.CanPaste, _editor.CanDelete), Is.EqualTo((false, true, false)));
            _editor.Paste();
            Assert.That(StatePaths(SecondEvent), Is.EqualTo(new[] { "franz" }));

            SelectRows(1);
            _editor.Delete();
            Assert.That(StatePaths(SecondEvent), Is.Empty);

            _editor.Undo();
            Assert.That(StatePaths(SecondEvent), Is.EqualTo(new[] { "franz" }));
        }
    }
}
