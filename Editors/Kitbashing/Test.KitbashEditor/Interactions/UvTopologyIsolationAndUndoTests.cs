using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Interactions;
using Editors.KitbasherEditor.UvEditor.Presentation;
using Editors.KitbasherEditor.UvEditor.Topology;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Xna.Framework;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.Interactions
{
    /// <summary>
    /// UV topology that is kept per mesh instance and restored by undo and redo. The meshes are two triangles that share no vertex and have the same UV at
    /// their first vertex (0 and 3), so welding those two points changes the topology and leaves the vertex and index arrays exactly as they are.
    /// </summary>
    [Apartment(ApartmentState.STA)]
    public sealed class UvTopologyIsolationAndUndoTests
    {
        private AssetEditorTestRunner _runner = null!;
        private SelectionManager _selection = null!;
        private SceneManager _scene = null!;
        private CommandManager _commands = null!;
        private KitbashToolLock _lock = null!;
        private readonly List<UvEditorViewModel> _opened = [];

        [SetUp]
        public void SetUp()
        {
            _opened.Clear();
            _runner = new AssetEditorTestRunner([new KitbasherPlugin()], configureServices: services =>
            {
                services.RemoveAll<IMouseComponent>();
                services.AddScoped<IMouseComponent>(_ => Mock.Of<IMouseComponent>(mouse => mouse.GetScreenSize() == new Vector2(400, 300)));
            });
            _runner.CreateCaContainer();
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor);
            _selection = Get<SelectionManager>();
            _scene = Get<SceneManager>();
            _commands = Get<CommandManager>();
            _lock = Get<KitbashToolLock>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var viewModel in _opened)
                viewModel.Dispose();
            _lock?.Dispose();
            _selection?.Dispose();
            _scene?.Dispose();
            _runner?.Dispose();
        }

        [Test]
        public void TwoMeshesWithIdenticalArrays_DoNotShareATopologyOnlyWeld()
        {
            var meshA = AddMesh();
            var meshB = AddMesh();
            Assert.That(meshB.Geometry.VertexArray, Is.EqualTo(meshA.Geometry.VertexArray));
            Assert.That(meshB.Geometry.IndexArray, Is.EqualTo(meshA.Geometry.IndexArray));
            var arrays = meshA.Geometry.VertexArray.ToArray();

            var editorA = Open(meshA);
            Select(editorA, 0, 3);
            Assert.That(editorA.Weld(), Is.True, editorA.ErrorText);
            Assert.That(meshA.Geometry.VertexArray, Is.EqualTo(arrays), "the weld changed no array");
            Assert.That(editorA.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(5));
            editorA.Dispose();

            var editorB = Open(meshB);
            var uv0 = editorB.Topology!.Channel(UvChannel.Uv0);
            Assert.That(uv0.PointCount, Is.EqualTo(6), "B has its own topology and nothing of A's weld");
            Assert.That(uv0.PointOfPhysical(0), Is.Not.EqualTo(uv0.PointOfPhysical(3)));
            editorB.Dispose();

            var editorAgain = Open(meshA);
            var uv0OfA = editorAgain.Topology!.Channel(UvChannel.Uv0);
            Assert.That(uv0OfA.PointCount, Is.EqualTo(5), "A still remembers its weld after the UV editor was closed and opened");
            Assert.That(uv0OfA.PointOfPhysical(0), Is.EqualTo(uv0OfA.PointOfPhysical(3)));
        }

        [Test]
        public void MeshThatIsRemoved_LeavesNothingForAnotherMeshWithTheSameArrays()
        {
            var memory = Get<UvTopologyMemory>();
            var meshA = AddMesh();
            var editorA = Open(meshA);
            Select(editorA, 0, 3);
            Assert.That(editorA.Weld(), Is.True);
            editorA.Dispose();
            meshA.Parent!.RemoveObject(meshA);
            memory.Forget(meshA);

            var meshB = AddMesh();
            var editorB = Open(meshB);

            Assert.That(editorB.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6));
        }

        [Test]
        public void Weld_OfPointsThatShareTheirUv_IsOneUndoStepAndRedoBringsItBack()
        {
            var mesh = AddMesh();
            var vertices = mesh.Geometry.VertexArray.ToArray();
            var indices = mesh.Geometry.IndexArray.ToArray();
            var editor = Open(mesh);
            Select(editor, 0, 3);

            Assert.That(editor.Weld(), Is.True, editor.ErrorText);

            Assert.That(_commands.UndoDescription, Is.EqualTo("Weld UV points"));
            Assert.That(mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(mesh.Geometry.IndexArray, Is.EqualTo(indices));
            var welded = editor.Topology!.Channel(UvChannel.Uv0);
            Assert.That(welded.PointCount, Is.EqualTo(5));
            Assert.That(welded.LogicalsOfPoint(welded.PointOfPhysical(0)), Is.EquivalentTo(new[] { editor.Topology.LogicalOfPhysical(0), editor.Topology.LogicalOfPhysical(3) }));

            Assert.That(_commands.TryUndo(), Is.True);

            Assert.That(mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(mesh.Geometry.IndexArray, Is.EqualTo(indices));
            var apart = editor.Topology!.Channel(UvChannel.Uv0);
            Assert.That(apart.PointCount, Is.EqualTo(6), "the two points are independent again");
            Assert.That(apart.LogicalsOfPoint(apart.PointOfPhysical(0)), Is.EqualTo(new[] { editor.Topology.LogicalOfPhysical(0) }));
            Assert.That(apart.LogicalsOfPoint(apart.PointOfPhysical(3)), Is.EqualTo(new[] { editor.Topology.LogicalOfPhysical(3) }));
            Assert.That(_commands.CanUndo(), Is.False, "the weld was the only step");

            Assert.That(_commands.TryRedo(), Is.True);

            Assert.That(mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(mesh.Geometry.IndexArray, Is.EqualTo(indices));
            var again = editor.Topology!.Channel(UvChannel.Uv0);
            Assert.That(again.PointCount, Is.EqualTo(5));
            Assert.That(again.LogicalsOfPoint(again.PointOfPhysical(0)), Is.EquivalentTo(new[] { editor.Topology.LogicalOfPhysical(0), editor.Topology.LogicalOfPhysical(3) }));
        }

        [Test]
        public void UndoOfATopologyOnlyWeld_WorksAfterTheUvEditorWasClosed()
        {
            var mesh = AddMesh();
            var editor = Open(mesh);
            Select(editor, 0, 3);
            Assert.That(editor.Weld(), Is.True);
            editor.Dispose();

            Assert.That(_commands.TryUndo(), Is.True, "the weld is in the history of the Kitbash editor, not in the UV editor");

            var reopened = Open(mesh);
            Assert.That(reopened.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6));
        }

        [Test]
        public void Weld_IsANewEdit_SoItEndsTheRedoOfAnEarlierUndoneEdit()
        {
            var mesh = AddMesh();
            var earlier = new EarlierEdit();
            Assert.That(_commands.TryRegisterApplied(earlier, hasChanges: true), Is.True);
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_commands.CanRedo, Is.True);

            var editor = Open(mesh);
            Select(editor, 0, 3);
            Assert.That(editor.Weld(), Is.True);
            editor.Dispose();

            Assert.That(_commands.CanRedo, Is.False, "a new edit was committed");
            Assert.That(_commands.TryUndo(), Is.True, "the weld");
            Assert.That(earlier.Applied, Is.False);
            Assert.That(Open(mesh).Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6));
        }

        [Test]
        public void WeldThatIsRefused_ChangesNothingAndLeavesNoStep()
        {
            var mesh = AddMesh();
            var vertices = mesh.Geometry.VertexArray.ToArray();
            var editor = Open(mesh);
            Select(editor, 0);

            Assert.That(editor.Weld(), Is.False);

            Assert.That(editor.ErrorText, Is.Not.Empty);
            Assert.That(mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(editor.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void Stack_OfPointsThatAlreadyShareTheirUvAndAreApart_ChangesNothingAndLeavesNoStep()
        {
            var mesh = AddMesh();
            var vertices = mesh.Geometry.VertexArray.ToArray();
            var editor = Open(mesh);
            Select(editor, 0, 3);

            Assert.That(editor.Stack(), Is.True, editor.ErrorText);

            Assert.That(mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(editor.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6), "still two points");
            Assert.That(_commands.CanUndo(), Is.False, "stack keeps the topology, so nothing changed");
        }

        private UvEditorViewModel Open(Rmv2MeshNode mesh)
        {
            var viewModel = new UvEditorViewModel(_lock, _selection, Get<IEventHub>(), Get<IPackFileService>(), Get<LocalizationManager>(), _commands, Get<UvTopologyMemory>());
            Assert.That(viewModel.TryOpen(mesh), Is.True);
            _opened.Add(viewModel);
            return viewModel;
        }

        private static void Select(UvEditorViewModel editor, params int[] physical)
        {
            var uv0 = editor.Topology!.Channel(editor.SelectedChannel);
            editor.ApplyCanvasSelection(physical.Select(uv0.PointOfPhysical).Distinct(), UvSelectMode.Replace);
        }

        private Rmv2MeshNode AddMesh() =>
            _scene.RootNode.AddObject(new Rmv2MeshNode(new MeshObject(new Mock<IGraphicsCardGeometry>().Object, "")
            {
                VertexArray =
                [
                    Vertex(0, 0, 0.25f, 0.75f), Vertex(1, 0, 0.5f, 0.75f), Vertex(0, 1, 0.25f, 1),
                    Vertex(5, 0, 0.25f, 0.75f), Vertex(6, 0, 0.5f, 0.25f), Vertex(5, 1, 0.25f, 0.5f),
                ],
                IndexArray = [0, 1, 2, 3, 4, 5],
            }, new WeightedMaterial(), null!, null!));

        private T Get<T>() where T : notnull => _runner.GetRequiredServiceInCurrentEditorScope<T>();

        private static VertexPositionNormalTextureCustom Vertex(float x, float y, float u, float v) => new()
        {
            Position = new Vector4(x, y, 0, 1), Normal = Vector3.UnitZ, Tangent = Vector3.UnitX, BiNormal = Vector3.UnitY,
            TextureCoordinate = new Vector2(u, v), TextureCoordinate1 = new Vector2(u + 10, v + 10),
        };

        private sealed class EarlierEdit : IRedoableCommand
        {
            public bool Applied { get; private set; } = true;
            public string HintText => "Earlier edit";
            public bool IsMutation => true;
            public void Execute() => Applied = true;
            public void Undo() => Applied = false;
            public void Redo() => Applied = true;
        }
    }
}
