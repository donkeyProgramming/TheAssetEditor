using Editors.KitbasherEditor;
using Editors.KitbasherEditor.ChildEditors.SaveDialog;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Core;
using Editors.KitbasherEditor.Services;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Lod;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using GameWorld.Core.Commands.Object;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles.Utility;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.SceneSaving
{
    internal class FailedSaveTests
    {
        static KitbasherViewModel OpenKarl(AssetEditorTestRunner runner, out GeometrySaveSettings saveSettings)
        {
            var karl = runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl);
            var editor = (KitbasherViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(karl)!;
            saveSettings = runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();
            saveSettings.IsUserInitialized = true;
            saveSettings.DisplayDialogOnNextSave = false;
            return editor;
        }

        static SaveResult? Save(AssetEditorTestRunner runner) =>
            runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>().Create<SaveCommand>().ExecuteWithResult();

        [TestCase(".rigid_model_v2")]
        [TestCase(".wsmodel")]
        public void A_file_that_cant_be_written_leaves_the_tab_unsaved(string failingExtension)
        {
            var saveService = new Mock<IFileSaveService>();
            saveService
                .Setup(x => x.Save(It.Is<string>(path => path.EndsWith(failingExtension)), It.IsAny<byte[]>(), It.IsAny<bool>()))
                .Throws(new System.IO.IOException("disk full"));

            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()], configureServices: services =>
            {
                services.RemoveAll<IFileSaveService>();
                services.AddScoped(_ => saveService.Object);
            });
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
            var editor = OpenKarl(runner, out _);
            editor.HasUnsavedChanges = true;

            var result = Save(runner);

            Assert.That(result!.Status, Is.False);
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void Saving_without_materials_or_a_mesh_still_counts_as_saved()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
            var editor = OpenKarl(runner, out var saveSettings);

            saveSettings.MaterialOutputType = MaterialStrategy.None;
            editor.HasUnsavedChanges = true;
            Assert.That(Save(runner)!.Status, Is.True);
            Assert.That(editor.HasUnsavedChanges, Is.False);

            saveSettings.MaterialOutputType = MaterialStrategy.WsModel_Warhammer3;
            saveSettings.GeometryOutputType = GeometryStrategy.None;
            editor.HasUnsavedChanges = true;
            Assert.That(Save(runner)!.Status, Is.True);
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void A_save_with_both_formats_set_to_None_fails_and_leaves_the_tab_unsaved()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
            var editor = OpenKarl(runner, out var saveSettings);
            Assert.That(saveSettings.NeedsDialog, Is.False);

            saveSettings.MaterialOutputType = MaterialStrategy.None;
            Assert.That(saveSettings.NeedsDialog, Is.False);
            saveSettings.GeometryOutputType = GeometryStrategy.None;
            Assert.That(saveSettings.NeedsDialog, Is.True, "the save window has to open, so that a format can be chosen");

            editor.HasUnsavedChanges = true;
            var mainNode = runner.GetRequiredServiceInCurrentEditorScope<SceneManager>().GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!;
            var result = runner.GetRequiredServiceInCurrentEditorScope<SaveService>().Save(mainNode, saveSettings);

            Assert.That(result.Status, Is.False);
            Assert.That(editor.HasUnsavedChanges, Is.True);
        }

        [Test]
        public void The_shared_Save_reports_whether_the_toolbars_Save_saved()
        {
            var saveService = new Mock<IFileSaveService>();
            saveService
                .Setup(x => x.Save(It.Is<string>(path => path.EndsWith(".wsmodel")), It.IsAny<byte[]>(), It.IsAny<bool>()))
                .Throws(new System.IO.IOException("disk full"));

            using (var runner = new AssetEditorTestRunner([new KitbasherPlugin()], configureServices: services =>
            {
                services.RemoveAll<IFileSaveService>();
                services.AddScoped(_ => saveService.Object);
            }))
            {
                runner.CreateCaContainer();
                runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
                var editor = OpenKarl(runner, out _);
                editor.HasUnsavedChanges = true;

                Assert.That(editor.Save(), Is.False);
                Assert.That(editor.HasUnsavedChanges, Is.True);
            }

            using (var runner = new AssetEditorTestRunner([new KitbasherPlugin()]))
            {
                runner.CreateCaContainer();
                runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
                var editor = OpenKarl(runner, out _);
                editor.HasUnsavedChanges = true;

                Assert.That(editor.Save(), Is.True);
                Assert.That(editor.HasUnsavedChanges, Is.False);
            }
        }

        [Test]
        public void Undoing_a_change_after_a_save_is_an_unsaved_change_and_undoing_a_selection_isnt()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
            var editor = OpenKarl(runner, out _);
            var mesh = runner.GetRequiredServiceInCurrentEditorScope<SceneManager>()
                .GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!.GetMeshesInLod(0, false)[0];
            var commandFactory = runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>();
            var commandManager = runner.GetRequiredServiceInCurrentEditorScope<CommandManager>();

            commandFactory.CreateWithBuilder<DeleteObjectsCommand>().Configure(x => x.Configure([mesh])).BuildAndExecute();
            Save(runner);
            Assert.That(editor.HasUnsavedChanges, Is.False);
            commandManager.Undo();
            Assert.That(editor.HasUnsavedChanges, Is.True);

            commandFactory.CreateWithBuilder<ObjectSelectionCommand>().Configure(x => x.Configure([mesh], false, false)).BuildAndExecute();
            Save(runner);
            commandManager.Undo();
            Assert.That(editor.HasUnsavedChanges, Is.False);
        }

        [Test]
        public void Saving_a_tab_with_no_model_does_nothing()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            var output = runner.CreateOutputPack();
            var editor = (KitbasherViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor)!;
            var saveSettings = runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();
            saveSettings.IsUserInitialized = true;
            saveSettings.DisplayDialogOnNextSave = false;

            Assert.That(() => Save(runner), Throws.Nothing);
            Assert.That(editor.Save(), Is.False, "nothing was saved");
            Assert.That(output.GetFileCount(), Is.Zero);
        }

        [Test]
        public void Keeping_the_models_LODs_doesnt_use_the_remembered_LOD_setup()
        {
            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()]);
            runner.CreateCaContainer();
            runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true);
            var kitbashSettings = runner.ServiceProvider.GetRequiredService<KitbashSettings>();
            kitbashSettings.ModelSaveDefaultsPerGame.Add(new KitbashSettings.ModelSaveDefaults(
                Game.Warhammer3, GeometryStrategy.Rmv7, MaterialStrategy.WsModel_Warhammer3, LodStrategy.NoLodGeneration, false));
            kitbashSettings.LodSetupPerGame.Add(new RememberedLodSetup
            {
                Game = Game.Warhammer3,
                Lods = [new RememberedLod { CameraDistance = 15, ReductionFactor = 1 }, new RememberedLod { CameraDistance = 9000, ReductionFactor = 0.4f }],
            });

            OpenKarl(runner, out _);
            var result = Save(runner);

            Assert.That(result!.Status, Is.True);
            Assert.That(result.GeneratedMesh!.LodHeaders.Select(x => x.LodCameraDistance), Is.EqualTo(new float[] { 20, 80, 100, 10000 }));
        }
    }
}
