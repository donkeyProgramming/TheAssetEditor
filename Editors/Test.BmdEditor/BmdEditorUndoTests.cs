using Editors.BmdEditor.ViewModels;
using Shared.Core.Commands;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.ToolCreation;
using Shared.GameFormats.Bmd;
using Test.TestingUtility.Shared;

namespace Test.BmdEditor
{
    [Apartment(ApartmentState.STA)]
    public class BmdEditorUndoTests
    {
        const string Path = @"prefabs\undo_test.bmd";

        // The header and section versions of an empty WH3 prefab
        static byte[] EmptyPrefab()
        {
            var file = new BmdFile { Header = new FastBinHeader { FastBin0 = "FASTBIN0", FastBinVersion = 27 } };
            foreach (var key in new[] { "AiHints", "AiHints.DirectedPoints", "AiHints.PolyLines", "AiHints.PolyLinesList", "AiHints.Separators",
                         "BattlefieldBuilding", "BattlefieldBuildingFar", "BmdCachedArea", "BmdInfo", "BmdOutline", "BuildingProjectileEmitter",
                         "CameraZone", "CSC", "Deployment", "GrassListReference", "LightProbe", "PointLight", "PolyMesh", "Sound", "SpotLight",
                         "TerraindDecal", "TerrainHole", "TerrainStencilBlendTriangle", "TreeListReference", "VfxInfo", "ZonesTemplate" })
                file.SectionVersions[key] = 1;
            file.SectionVersions["CaptureLocation"] = 11;
            file.SectionVersions["Prop"] = 2;
            file.SectionVersions["ToggleableBuildingSlot"] = 7;
            return BmdWriter.Write(file);
        }

        static BmdEditorViewModel OpenEditor()
        {
            var runner = new AssetEditorTestRunner();
            var pack = runner.CreateOutputPack();
            runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("prefabs", PackFile.CreateFromBytes("undo_test.bmd", EmptyPrefab()))]);
            var file = runner.PackFileService.FindFile(Path)!;
            return runner.CommandFactory.Create<OpenEditorCommand>().Execute<BmdEditorViewModel>(file, EditorEnums.BMD_Editor);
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
            editor.DeleteSelectedCommand.Execute(null);
            Assert.That(editor.PointLights, Is.Empty);

            editor.UndoCommand.Execute(null);
            Assert.That(editor.SelectedComponent, Is.SameAs(editor.PointLights.Single()));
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
