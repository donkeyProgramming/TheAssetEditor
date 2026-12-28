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
                runner.GetRequiredServiceInCurrentEditorScope<CommandManager>());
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

        /// <summary>Moves one triangle, splits and moves another, saves, and checks every corner of the model against what those two edits should have done.</summary>
        [Test]
        public void MoveThenSplitAndMoveInTheUvEditor_EachEffectIsInTheSavedModel()
        {
            var (runner, editor) = CreateKitbashTool(TestFiles.RomePack_MeshSkin);
            var scene = editor.SceneExplorer.SceneManager;
            var mesh = SceneNodeHelper.GetChildrenOfType<Rmv2MeshNode>(scene.RootNode)[0];
            var before = mesh.Geometry.VertexArray.ToArray();
            var beforeIndices = mesh.Geometry.IndexArray.ToArray();

            using var viewModel = new UvEditorViewModel(
                runner.GetRequiredServiceInCurrentEditorScope<KitbashToolLock>(),
                runner.GetRequiredServiceInCurrentEditorScope<SelectionManager>(),
                runner.GetRequiredServiceInCurrentEditorScope<IEventHub>(),
                runner.GetRequiredServiceInCurrentEditorScope<IPackFileService>(),
                runner.GetRequiredServiceInCurrentEditorScope<LocalizationManager>(),
                runner.GetRequiredServiceInCurrentEditorScope<CommandManager>());
            Assert.That(viewModel.TryOpen(mesh), Is.True);

            // First edit: the first triangle and everything that shares its UV points is moved
            var shift = new Vector2(0.25f, 0);
            var uv0 = viewModel.Topology!.Channel(UvChannel.Uv0);
            var firstPoints = beforeIndices.Take(3).Select(i => uv0.PointOfPhysical(i)).Distinct().ToHashSet();
            var firstMoved = Enumerable.Range(0, before.Length).Where(v => firstPoints.Contains(uv0.PointOfPhysical(v))).ToHashSet();
            viewModel.ApplyCanvasSelection(firstPoints, UvSelectMode.Replace);
            Assert.That(viewModel.BeginMove(), Is.True);
            viewModel.UpdateMove(shift);
            Assert.That(viewModel.CommitMove(), Is.True);

            // Second edit: a triangle that shares points with the rest of the model is cut loose and moved
            var farAway = new Vector2(3, 0);
            var splitTriangle = -1;
            for (var triangle = 1; triangle < 200 && splitTriangle < 0; triangle++)
            {
                var current = viewModel.Topology!.Channel(UvChannel.Uv0);
                var corners = beforeIndices.Skip(triangle * 3).Take(3).Select(i => current.PointOfPhysical(i)).Distinct();
                viewModel.ApplyCanvasSelection(corners, UvSelectMode.Replace);
                if (viewModel.Split())
                    splitTriangle = triangle;
            }
            Assert.That(splitTriangle, Is.GreaterThan(0), "a triangle that shares points with the rest of the model was found");
            Assert.That(viewModel.BeginMove(), Is.True);
            viewModel.UpdateMove(farAway);
            Assert.That(viewModel.CommitMove(), Is.True);

            // The split added vertices and nothing else about the shape changed
            var edited = mesh.Geometry.VertexArray.ToArray();
            var editedIndices = mesh.Geometry.IndexArray.ToArray();
            Assert.That(edited.Length, Is.GreaterThan(before.Length));
            Assert.That(editedIndices.Length, Is.EqualTo(beforeIndices.Length));
            for (var corner = 0; corner < beforeIndices.Length; corner++)
            {
                var source = before[beforeIndices[corner]];
                var now = edited[editedIndices[corner]];
                var expected = source.TextureCoordinate;
                if (firstMoved.Contains(beforeIndices[corner]))
                    expected += shift;
                if (corner / 3 == splitTriangle)
                    expected += farAway;

                Assert.That(now.Position, Is.EqualTo(source.Position), $"corner {corner}: the 3D shape is unchanged");
                Assert.That(now.TextureCoordinate.X, Is.EqualTo(expected.X).Within(1e-4f), $"corner {corner}: UV0 has exactly the two edits");
                Assert.That(now.TextureCoordinate.Y, Is.EqualTo(expected.Y).Within(1e-4f), $"corner {corner}: UV0 has exactly the two edits");
                Assert.That(now.TextureCoordinate1, Is.EqualTo(source.TextureCoordinate1), $"corner {corner}: UV1 is untouched");
            }

            // The model that is written has the same corners
            var saved = SaveAndGetMesh(runner);
            Assert.That(saved.VertexList.Length, Is.EqualTo(edited.Length));
            Assert.That(saved.IndexList, Is.EqualTo(editedIndices));
            for (var corner = 0; corner < editedIndices.Length; corner++)
            {
                var written = saved.VertexList[saved.IndexList[corner]];
                var now = edited[editedIndices[corner]];
                Assert.That(written.Uv.X, Is.EqualTo(now.TextureCoordinate.X).Within(0.01f), $"corner {corner}");
                Assert.That(written.Uv.Y, Is.EqualTo(now.TextureCoordinate.Y).Within(0.01f), $"corner {corner}");
                Assert.That(written.Position.X, Is.EqualTo(now.Position.X).Within(0.01f), $"corner {corner}");
                Assert.That(written.Position.Y, Is.EqualTo(now.Position.Y).Within(0.01f), $"corner {corner}");
                Assert.That(written.Position.Z, Is.EqualTo(now.Position.Z).Within(0.01f), $"corner {corner}");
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
