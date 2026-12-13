using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Core;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.UiCommands;
using Editors.Shared.Core.ImportExport;
using GameWorld.Core.Animation;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Xna.Framework;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.RigidModel;
using Test.KitbashEditor.LoadAndSave;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.UiCommands
{
    internal class QuickExportPosedMeshCommandTests
    {
        [Test]
        public void Exporting_a_pose_leaves_the_model_its_save_settings_and_the_pack_alone()
        {
            PackFile? exported = null;
            var exporter = new Mock<IExportFileContextMenuHelper>();
            exporter.Setup(x => x.CanExportFile(It.IsAny<PackFile>())).Returns(true);
            exporter.Setup(x => x.ShowDialog(It.IsAny<PackFile>())).Callback<PackFile>(x => exported = x);

            using var runner = new AssetEditorTestRunner([new KitbasherPlugin()], configureServices: services =>
            {
                services.RemoveAll<IExportFileContextMenuHelper>();
                services.AddTransient(_ => exporter.Object);
            });
            runner.CreateCaContainer();
            var output = runner.LoadPackFile(TestFiles.KarlPackFile, true, loadAsGamePack: true)!;
            var karl = runner.PackFileService.FindFile(TestFiles.RmvFilePathKarl);
            var editor = (KitbasherViewModel)runner.CommandFactory.Create<OpenEditorCommand>().Execute(karl)!;

            var saveSettings = runner.GetRequiredServiceInCurrentEditorScope<GeometrySaveSettings>();
            var outputName = saveSettings.OutputName;
            var displayName = editor.DisplayName;
            editor.HasUnsavedChanges = true;

            var model = runner.GetRequiredServiceInCurrentEditorScope<SceneManager>().GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel)!;
            var lods = model.GetLodNodes();
            var meshesBefore = lods.Select(x => x.GetAllModels(false)).ToList();
            var visibilityBefore = meshesBefore.SelectMany(x => x).Select(x => x.IsVisible).ToList();

            // Karl standing still: no skeleton file is in the test pack, so the bones are simply left where they are
            var frame = new AnimationFrame();
            for (var i = 0; i < 256; i++)
                frame.BoneTransforms.Add(new AnimationFrame.BoneKeyFrame { BoneIndex = i, ParentBoneIndex = -1, Rotation = Quaternion.Identity, Scale = Vector3.One, WorldTransform = Matrix.Identity });
            runner.GetRequiredServiceInCurrentEditorScope<AnimationsContainerComponent>().Get("MainPlayer")!.SetManualFrame(frame);

            var selection = new ObjectSelectionState();
            selection.ModifySelection([meshesBefore[0][0], meshesBefore[0][1]], false);
            runner.GetRequiredServiceInCurrentEditorScope<SelectionManager>().SetState(selection);

            runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>().Create<QuickExportPosedMeshCommand>().Execute();

            Assert.That(exported, Is.Not.Null, "the export window was shown");
            var posed = ModelFactory.Create().Load(exported!.DataSource.ReadData());
            Assert.That(posed.ModelList[0], Has.Length.EqualTo(2));
            Assert.That(posed.ModelList[0][0].Mesh.VertexList, Has.Length.EqualTo(meshesBefore[0][0].Geometry.VertexCount()));

            Assert.Multiple(() =>
            {
                Assert.That(output.GetFileCount(), Is.Zero, "nothing is added to the pack");
                Assert.That(saveSettings.OutputName, Is.EqualTo(outputName), "the next save goes where it did before");
                Assert.That(editor.HasUnsavedChanges, Is.True, "the model itself wasn't saved");
                Assert.That(editor.DisplayName, Is.EqualTo(displayName));
                Assert.That(model.GetLodNodes(), Is.EqualTo(lods));
                Assert.That(model.GetLodNodes().Select(x => x.GetAllModels(false)), Is.EqualTo(meshesBefore));
                Assert.That(meshesBefore.SelectMany(x => x).Select(x => x.IsVisible), Is.EqualTo(visibilityBefore));
            });
        }
    }
}
