using System.Text.Json;
using Editors.Audio.AudioEditor.Core;
using Editors.Audio.Shared.AudioProject.Models;
using Editors.Audio.Shared.GameInformation.Warhammer3;

namespace Test.Audio
{
    // The Audio Editor's undo keeps the project as saved (ToJson) and rebuilds the working project from it the way
    // loading does, so that rebuild has to give back exactly the project that was saved.
    public class AudioEditorUndoSnapshotTests
    {
        [Test]
        public void A_saved_project_rebuilt_into_a_working_project_saves_the_same()
        {
            var working = AudioProjectFile.CreateNew("english(uk)", "dialogue");
            var playAction = Editors.Audio.Shared.AudioProject.Models.Action.CreatePlay(1, global::Shared.GameFormats.Wwise.Enums.AkBkHircType.Sound, 2, 3);
            working.SoundBanks[0].ActionEvents.Add(new ActionEvent(10, "Play_dialogue", [playAction], Wh3ActionEventType.BattleAbilities));
            var saved = AudioEditorFileService.ToJson(working);

            var rebuilt = AudioEditorFileService.CreateWorkingProject(JsonSerializer.Deserialize<AudioProjectFile>(saved)!, "dialogue");

            Assert.That(saved, Does.Contain("Play_dialogue"));
            Assert.That(AudioEditorFileService.ToJson(rebuilt), Is.EqualTo(saved));
        }
    }
}
