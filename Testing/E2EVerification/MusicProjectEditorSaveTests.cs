using Editors.MusicProjectEditor;
using Editors.MusicProjectEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.PackFiles.Models;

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
        public void Saving_a_renamed_project_writes_the_renamed_file()
        {
            _editor.Save();

            _runner.PackFileService.RenameFile(_mod, _editor.CurrentFile, "renamed.mproj");
            Assert.That(_editor.Save(), Is.True);

            Assert.That(_editor.DisplayName, Is.EqualTo("renamed.mproj"));
            Assert.That(_runner.PackFileService.FindFile(@"audio\audio_projects\renamed.mproj", _mod), Is.Not.Null);
            Assert.That(_runner.PackFileService.FindFile(@"audio\audio_projects\music.mproj", _mod), Is.Null);
        }
    }
}
