using Editors.CscEditor;
using Editors.CscEditor.Data;
using Editors.CscEditor.ViewModels;
using Moq;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace Test.CscEditor
{
    /// <summary>The editor's file transaction (load, dirty state, save) when a load or a save doesn't go through,
    /// on the editor the app opens.</summary>
    [Apartment(ApartmentState.STA)]
    public class CscSaveFailureTests
    {
        const string OriginalPath = @"composite_scene\original.csc";

        AssetEditorTestRunner _runner = null!;
        IPackFileContainer _output = null!;

        [SetUp]
        public void Setup()
        {
            _runner = new AssetEditorTestRunner([new CscEditorPlugin()]);
            _output = _runner.CreateOutputPack();
        }

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        // The original scene opened from the output pack, with one unsaved change: a point light added
        CscEditorViewModel OpenEdited()
        {
            var original = PackFile.CreateFromBytes("original.csc", CscSceneRoundTripTests.BuildSceneWithManifestBytes());
            _runner.PackFileService.AddFilesToPack(_output, [new NewPackFileEntry("composite_scene", original)]);
            var file = _runner.PackFileService.FindFile(OriginalPath, _output)!;
            var editor = (CscEditorViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(file, CscEditorPlugin.CscEditor);

            editor.AddPointLightCommand.Execute(null);
            Assert.That(editor.HasUnsavedChanges, Is.True, "precondition: adding a light is an unsaved change");
            return editor;
        }

        static int PointLights(CscScene scene) => scene.Elements.Count(x => x.Kind == CscElementKind.PointLight);

        [Test]
        public void Failed_replacement_load_keeps_previous_document_and_save_destination()
        {
            var editor = OpenEdited();
            var file = editor.CurrentFile;
            var scene = editor.SceneData!;

            _runner.Dialogs.Setup(x => x.ShowYesNoBox(It.IsAny<string>(), It.IsAny<string>())).Returns(ShowMessageBoxResult.OK);
            _runner.PackFileDialogs.Setup(x => x.DisplayBrowseDialog(It.IsAny<List<string>>()))
                .Returns(new BrowseDialogResultFile(true, PackFile.CreateFromBytes("invalid.csc", [0, 1, 2, 3])));
            editor.OpenCommand.Execute(null);

            _runner.Dialogs.Verify(x => x.ShowExceptionWindow(It.IsAny<Exception>(), It.IsAny<string>()), Times.Once);
            Assert.Multiple(() =>
            {
                Assert.That(editor.CurrentFile, Is.SameAs(file));
                Assert.That(editor.DisplayName, Is.EqualTo("original.csc"));
                Assert.That(editor.SceneData, Is.SameAs(scene));
                Assert.That(editor.HasUnsavedChanges, Is.True);
            });

            Assert.That(editor.Save(), Is.True);
            var saved = _runner.PackFileService.FindFile(OriginalPath, _output)!;
            Assert.Multiple(() =>
            {
                Assert.That(PointLights(CscScene.Load(saved.DataSource.ReadData())), Is.EqualTo(PointLights(scene)).And.GreaterThan(0));
                Assert.That(editor.HasUnsavedChanges, Is.False);
            });
        }

        [Test]
        public void A_save_that_does_not_complete_keeps_the_unsaved_changes()
        {
            // A new scene has no file yet, so saving asks where; cancelling that is a save that doesn't complete
            var editor = (CscEditorViewModel)_runner.CommandFactory.Create<OpenEditorCommand>().Execute(CscEditorPlugin.CscEditor);
            editor.NewCommand.Execute(null);
            _runner.PackFileDialogs.Setup(x => x.DisplaySaveDialog(It.IsAny<IPackFileService>(), It.IsAny<List<string>>()))
                .Returns(new SaveDialogResult(false, null, null));

            Assert.That(editor.Save(), Is.False);
            Assert.That(editor.HasUnsavedChanges, Is.True);
            Assert.That(editor.CurrentFile, Is.Null);
        }

        [Test]
        public void A_save_that_throws_keeps_the_unsaved_changes_and_says_so()
        {
            var editor = OpenEdited();
            _runner.PackFileService.SetEditablePack(null); // the save service throws when there's nowhere to save

            Assert.That(editor.Save(), Is.False);
            Assert.That(editor.HasUnsavedChanges, Is.True);
            _runner.Dialogs.Verify(x => x.ShowExceptionWindow(It.IsAny<Exception>(), It.IsAny<string>()), Times.Once);
        }
    }
}
