using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Interactions;
using Editors.KitbasherEditor.UvEditor.Presentation;
using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.LoadAndSave
{
    /// <summary>A real model edited in the UV editor ends up in the saved file as it is in the scene.</summary>
    [Apartment(ApartmentState.STA)]
    internal class LoadAndSave_UvEdit : LoadAndSaveBase
    {
        [Test]
        public void SplitAndMoveInTheUvEditor_IsWhatTheSaveWrites()
        {
            var (runner, editor) = CreateKitbashTool(TestFiles.RomePack_MeshSkin);
            var scene = editor.SceneExplorer.SceneManager;
            var mesh = SceneNodeHelper.GetChildrenOfType<Rmv2MeshNode>(scene.RootNode)[0];
            var originalVertexCount = mesh.Geometry.VertexCount();
            var originalPositions = mesh.Geometry.VertexArray.Select(vertex => vertex.Position).ToArray();

            using var viewModel = new UvEditorViewModel(
                runner.GetRequiredServiceInCurrentEditorScope<KitbashToolLock>(),
                runner.GetRequiredServiceInCurrentEditorScope<SelectionManager>(),
                runner.GetRequiredServiceInCurrentEditorScope<IEventHub>(),
                runner.GetRequiredServiceInCurrentEditorScope<IPackFileService>(),
                runner.GetRequiredServiceInCurrentEditorScope<LocalizationManager>(),
                runner.GetRequiredServiceInCurrentEditorScope<CommandManager>(),
                runner.GetRequiredServiceInCurrentEditorScope<IKitbashMeshEditService>());
            Assert.That(viewModel.TryOpen(mesh), Is.True);

            var split = false;
            for (var triangle = 0; triangle < 200 && !split; triangle++)
            {
                var uv0 = viewModel.Topology!.Channel(UvChannel.Uv0);
                var corners = mesh.Geometry.IndexArray.Skip(triangle * 3).Take(3).Select(i => uv0.PointOfPhysical(i)).Distinct();
                viewModel.ApplyCanvasSelection(corners, UvSelectMode.Replace);
                split = viewModel.Split();
            }
            Assert.That(split, Is.True, "a triangle that shares points with the rest of the model was found");

            Assert.That(viewModel.BeginMove(), Is.True);
            viewModel.UpdateMove(new Vector2(3, 0));
            Assert.That(viewModel.CommitMove(), Is.True);

            var edited = mesh.Geometry.VertexArray.ToArray();
            var editedIndices = mesh.Geometry.IndexArray.ToArray();
            Assert.That(edited.Length, Is.GreaterThan(originalVertexCount));
            for (var i = 0; i < originalVertexCount; i++)
                Assert.That(edited[i].Position, Is.EqualTo(originalPositions[i]), "the 3D shape is unchanged");

            var saved = SaveAndGetMesh(runner);

            Assert.That(saved.VertexList.Length, Is.EqualTo(edited.Length));
            Assert.That(saved.IndexList, Is.EqualTo(editedIndices));
            for (var i = 0; i < edited.Length; i++)
            {
                Assert.That(saved.VertexList[i].Uv.X, Is.EqualTo(edited[i].TextureCoordinate.X).Within(0.01f));
                Assert.That(saved.VertexList[i].Uv.Y, Is.EqualTo(edited[i].TextureCoordinate.Y).Within(0.01f));
            }
        }

        private Shared.GameFormats.RigidModel.RmvMesh SaveAndGetMesh(AssetEditorTestRunner runner)
        {
            var saveSettings = runner.GetRequiredServiceInCurrentEditorScope<Editors.KitbasherEditor.Services.SceneSaving.GeometrySaveSettings>();
            saveSettings.IsUserInitialized = true;
            saveSettings.DisplayDialogOnNextSave = false;

            var factory = runner.GetRequiredServiceInCurrentEditorScope<IUiCommandFactory>();
            var result = factory.Create<Editors.KitbasherEditor.ChildEditors.SaveDialog.SaveCommand>().ExecuteWithResult();
            Assert.That(result?.GeneratedMesh, Is.Not.Null);
            return result!.GeneratedMesh!.ModelList[0][0].Mesh;
        }
    }
}
