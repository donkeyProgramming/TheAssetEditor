using Editors.Audio.Shared.AudioProject;
using Editors.Audio.Shared.AudioProject.Models;
using Editors.Audio.Shared.Storage;
using Editors.MusicProjectEditor.ViewModels;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Editors.MusicProjectEditor.MusicProject;
using Editors.MusicProjectEditor.MusicProject.Compiler;
using Editors.MusicProjectEditor.MusicProject.Models;

namespace E2EVerification
{
    public class MusicProjectEditorUndoTests
    {
        static MusicProjectEditorViewModel Create()
        {
            var dialogs = new Mock<IStandardDialogs>();
            dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);

            var music = new Mock<IMusicAudioProjectService>();
            music.Setup(x => x.CreateNew()).Returns(() => new MusicProjectFile
            {
                Music = new MusicProjectData { Cultures = [new MusicCulture { AudioState = "first" }, new MusicCulture { AudioState = "second" }] },
            });
            music.Setup(x => x.RemoveCulture(It.IsAny<MusicProjectFile>(), It.IsAny<MusicCulture>()))
                .Callback<MusicProjectFile, MusicCulture>((project, culture) => project.Music.Cultures.Remove(culture));

            return new MusicProjectEditorViewModel(Mock.Of<IPackFileService>(), dialogs.Object, new UnsavedChangesGuard(dialogs.Object, new LocalizationManager()), Mock.Of<IPackFileDialogs>(), Mock.Of<IAudioProjectFileService>(), music.Object,
                Mock.Of<IMusicScriptBuildService>(), Mock.Of<IMusicProjectCompilerService>(), Mock.Of<IMusicVanillaReferenceService>(), Mock.Of<IAudioRepository>(), null!);
        }

        [Test]
        public void Removing_a_culture_undoes_and_selects_it_again()
        {
            var editor = Create();
            editor.NewCommand.Execute(null);
            Assert.That(editor.HasUnsavedChanges, Is.True, "a new project is unsaved");
            Assert.That(editor.CanUndo, Is.False);

            editor.SelectedCulture = editor.Cultures[1];
            editor.RemoveCultureCommand.Execute(null);
            Assert.That(editor.Cultures.Select(x => x.MusicCulture.AudioState), Is.EqualTo(new[] { "first" }));

            editor.UndoCommand.Execute(null);
            Assert.That(editor.Cultures.Select(x => x.MusicCulture.AudioState), Is.EqualTo(new[] { "first", "second" }));
            Assert.That(editor.SelectedCulture, Is.SameAs(editor.Cultures[1]));
            Assert.That(editor.HasUnsavedChanges, Is.True, "back to the new project, which was never saved");

            editor.RedoCommand.Execute(null);
            Assert.That(editor.Cultures, Has.Count.EqualTo(1));
        }
    }
}
