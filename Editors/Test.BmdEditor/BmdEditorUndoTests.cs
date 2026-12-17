using Editors.BmdEditor;
using Editors.BmdEditor.Elements;
using Editors.BmdEditor.Services;
using Editors.BmdEditor.ViewModels;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.Bmd;
using Test.TestingUtility.Shared;

namespace Test.BmdEditor
{
    [Apartment(ApartmentState.STA)]
    public class BmdEditorUndoTests
    {
        const string Path = @"prefabs\undo_test.bmd";

        static byte[] EmptyPrefab() => BmdWriter.Write(BmdElementFactory.CreateEmptyPrefab());

        AssetEditorTestRunner _runner = null!;

        [TearDown]
        public void DisposeRunner() => _runner.Dispose();

        BmdEditorViewModel OpenEditor()
        {
            var runner = _runner = new AssetEditorTestRunner([new BmdEditorPlugin()]);
            var pack = runner.CreateOutputPack();
            runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("prefabs", PackFile.CreateFromBytes("undo_test.bmd", EmptyPrefab()))]);
            var file = runner.PackFileService.FindFile(Path)!;
            return runner.CommandFactory.Create<OpenEditorCommand>().Execute<BmdEditorViewModel>(file, BmdEditorPlugin.BmdEditor);
        }

        [Test]
        public void Adding_an_element_undoes_and_redoes()
        {
            var editor = OpenEditor();
            Assert.That(editor.CanUndo, Is.False);

            editor.AddPointLightCommand.Execute(null);
            Assert.That(editor.BmdFile!.PointLights, Has.Count.EqualTo(1));
            Assert.That(editor.HasUnsavedChanges, Is.True);

            editor.UndoCommand.Execute(null);
            Assert.That(editor.BmdFile!.PointLights, Is.Empty);
            Assert.That(editor.PointLights, Is.Empty);
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.RedoCommand.Execute(null);
            Assert.That(editor.BmdFile!.PointLights, Has.Count.EqualTo(1));
            Assert.That(editor.PointLights, Has.Count.EqualTo(1));
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void A_field_edit_undoes_and_keeps_the_element_selected()
        {
            var editor = OpenEditor();
            editor.AddPointLightCommand.Execute(null);
            var light = editor.PointLights.Single();
            editor.SelectComponent(light);

            light.PositionX = 12;
            Assert.That(editor.BmdFile!.PointLights[0].Position.X, Is.EqualTo(12));

            editor.UndoCommand.Execute(null);
            Assert.That(editor.BmdFile!.PointLights[0].Position.X, Is.EqualTo(0));
            Assert.That(editor.SelectedComponent, Is.SameAs(editor.PointLights.Single()));
        }

        [Test]
        public void Undoing_a_delete_selects_the_element_again()
        {
            var editor = OpenEditor();
            editor.AddPointLightCommand.Execute(null);
            editor.SelectComponent(editor.PointLights.Single());
            editor.Delete();
            Assert.That(editor.PointLights, Is.Empty);

            editor.UndoCommand.Execute(null);
            Assert.That(editor.SelectedComponent, Is.SameAs(editor.PointLights.Single()));
        }

        [Test]
        public void Delete_is_only_for_an_element_of_this_file()
        {
            var editor = OpenEditor();
            Assert.That(editor.CanDelete, Is.False);

            editor.AddPointLightCommand.Execute(null);
            editor.SelectComponent(editor.PointLights.Single());
            Assert.That(editor.CanDelete, Is.True);

            // As an element of a referenced BMD is: shown here, but not in this file
            editor.SelectedComponent = new PointLightInfoViewModel(BmdElementFactory.CreatePointLight());
            Assert.That(editor.CanDelete, Is.False);
            editor.Delete();
            Assert.That(editor.PointLights, Has.Count.EqualTo(1));
        }

        [Test]
        public void Saving_clears_unsaved_and_undo_past_it_marks_unsaved_again()
        {
            var editor = OpenEditor();
            editor.AddPointLightCommand.Execute(null);
            Assert.That(editor.Save(), Is.True);
            Assert.That(editor.HasUnsavedChanges, Is.False);

            editor.UndoCommand.Execute(null);
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }
    }
}
