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
using Microsoft.Xna.Framework.Graphics;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.Services;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.Interactions
{
    /// <summary>Splitting and merging UV points from the UV editor: one undo step each, the 3D shape never changes.</summary>
    [Apartment(ApartmentState.STA)]
    public sealed class UvEditorSplitMergeTests
    {
        private AssetEditorTestRunner _runner = null!;
        private SelectionManager _selection = null!;
        private SceneManager _scene = null!;
        private CommandManager _commands = null!;
        private KitbashToolLock _lock = null!;
        private Rmv2MeshNode _mesh = null!;
        private UvEditorViewModel _viewModel = null!;

        [SetUp]
        public void SetUp()
        {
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

            var graphics = new Mock<IGraphicsCardGeometry>();

            // A quad of two triangles (0,1,2) and (0,2,3) with continuous UV
            _mesh = _scene.RootNode.AddObject(new Rmv2MeshNode(new MeshObject(graphics.Object, "")
            {
                VertexArray = [Vertex(0, 0, 0, 0), Vertex(1, 0, 1, 0), Vertex(1, 1, 1, 1), Vertex(0, 1, 0, 1)],
                IndexArray = [0, 1, 2, 0, 2, 3],
            }, new WeightedMaterial(), null!, null!));

            // The memory of the Kitbash editor, which the view model gets from the container
            _viewModel = new UvEditorViewModel(_lock, _selection, Get<IEventHub>(), Get<IPackFileService>(), Get<LocalizationManager>(), _commands, Get<UvTopologyMemory>());
            Assert.That(_viewModel.TryOpen(_mesh), Is.True);
        }

        [TearDown]
        public void TearDown()
        {
            _viewModel?.Dispose();
            _lock?.Dispose();
            _selection?.Dispose();
            _scene?.Dispose();
            _runner?.Dispose();
        }

        [Test]
        public void Split_DetachesTheFaceKeepsItSelectedAndIsOneUndoStep()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(0, 1, 2);
            Assert.That(_viewModel.CanSplit, Is.True);

            Assert.That(_viewModel.Split(), Is.True);

            var vertices = _mesh.Geometry.VertexArray;
            Assert.That(vertices.Length, Is.EqualTo(6));
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(new ushort[] { 4, 1, 5, 0, 2, 3 }));
            Assert.That(vertices[4].Position, Is.EqualTo(before[0].Position), "the 3D shape is unchanged");
            Assert.That(vertices[5].Position, Is.EqualTo(before[2].Position));
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6), "the detached points stay separate");
            Assert.That(_viewModel.Selection!.Count, Is.EqualTo(3), "the detached face stays selected");

            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void Split_ThenMove_LeavesTheOtherFaceInPlace()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(0, 1, 2);
            _viewModel.Split();

            Assert.That(_viewModel.BeginMove(), Is.True);
            _viewModel.UpdateMove(new Vector2(2, 0));
            Assert.That(_viewModel.CommitMove(), Is.True);

            var vertices = _mesh.Geometry.VertexArray;
            Assert.That(vertices[4].TextureCoordinate, Is.EqualTo(before[0].TextureCoordinate + new Vector2(2, 0)));
            Assert.That(vertices[1].TextureCoordinate, Is.EqualTo(before[1].TextureCoordinate + new Vector2(2, 0)));
            Assert.That(vertices[5].TextureCoordinate, Is.EqualTo(before[2].TextureCoordinate + new Vector2(2, 0)));
            Assert.That(vertices[0].TextureCoordinate, Is.EqualTo(before[0].TextureCoordinate));
            Assert.That(vertices[2].TextureCoordinate, Is.EqualTo(before[2].TextureCoordinate));
            Assert.That(vertices[3].TextureCoordinate, Is.EqualTo(before[3].TextureCoordinate));
            for (var i = 0; i < before.Length; i++)
                Assert.That(vertices[i].TextureCoordinate1, Is.EqualTo(before[i].TextureCoordinate1), "the other UV channel is untouched");

            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_commands.CanUndo(), Is.False);

            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6), "the split points stay separate after redo");
        }

        [Test]
        public void Split_OnAMeshWithDuplicatedVertices_ThenUndo_LeavesNoSplitPointsBehind()
        {
            // The quad of the other tests plus a triangle that has its own copy (4) of vertex 1, so vertex 1 is one UV point with it
            _viewModel.Dispose();
            var mesh = _scene.RootNode.AddObject(new Rmv2MeshNode(new MeshObject(new Mock<IGraphicsCardGeometry>().Object, "")
            {
                VertexArray = [Vertex(0, 0, 0, 0), Vertex(1, 0, 1, 0), Vertex(1, 1, 1, 1), Vertex(0, 1, 0, 1), Vertex(1, 0, 1, 0), Vertex(2, 0, 2, 0), Vertex(2, 1, 2, 1)],
                IndexArray = [0, 1, 2, 0, 2, 3, 4, 5, 6],
            }, new WeightedMaterial(), null!, null!));
            _viewModel = new UvEditorViewModel(_lock, _selection, Get<IEventHub>(), Get<IPackFileService>(), Get<LocalizationManager>(), _commands);
            Assert.That(_viewModel.TryOpen(mesh), Is.True);
            var pointsBefore = _viewModel.Topology!.Channel(UvChannel.Uv0).PointCount;
            SelectPhysical(0, 1, 2);

            Assert.That(_viewModel.Split(), Is.True, _viewModel.ErrorText);
            Assert.That(mesh.Geometry.VertexArray.Length, Is.GreaterThan(7));
            Assert.That(_commands.TryUndo(), Is.True);

            Assert.That(mesh.Geometry.VertexArray.Length, Is.EqualTo(7));
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(pointsBefore), "the points are the ones a fresh load of the mesh has");
        }

        [Test]
        public void Split_WhenNoFaceIsFullySelected_ChangesNothing()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(0, 1);

            Assert.That(_viewModel.Split(), Is.False);

            Assert.That(_viewModel.ErrorText, Is.Not.Empty);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void Stack_MovesThePointsToTheirAverageAsOneUndoStep()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(0, 2);
            Assert.That(_viewModel.CanStack, Is.True);

            Assert.That(_viewModel.Stack(), Is.True);

            var vertices = _mesh.Geometry.VertexArray;
            Assert.That(vertices[0].TextureCoordinate, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(vertices[2].TextureCoordinate, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(vertices[1].TextureCoordinate, Is.EqualTo(before[1].TextureCoordinate));
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(4), "stacked points stay separate points");

            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_commands.CanUndo(), Is.False);

            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(_mesh.Geometry.VertexArray[0].TextureCoordinate, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(4), "still separate after redo");
        }

        [Test]
        public void Weld_JoinsThePointsOfTwoVerticesAsOneUndoStep_AndSurvivesUndoAndRedo()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(0, 2);
            Assert.That(_viewModel.CanWeld, Is.True);

            Assert.That(_viewModel.Weld(), Is.True);

            var vertices = _mesh.Geometry.VertexArray;
            Assert.That(vertices[0].TextureCoordinate, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(vertices[2].TextureCoordinate, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(vertices.Length, Is.EqualTo(4), "no vertex is added or removed");
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(new ushort[] { 0, 1, 2, 0, 2, 3 }));
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(3));
            Assert.That(_viewModel.LogicalVertexCount, Is.EqualTo(4), "the logical vertices are the same");

            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(4));
            Assert.That(_commands.CanUndo(), Is.False);

            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(3), "welded again after redo");
        }

        [Test]
        public void SelectingAWeldedPoint_SelectsAllItsVerticesAndEitherVertexSelectsThePoint()
        {
            SelectPhysical(0, 2);
            _viewModel.Weld();
            var uv0 = _viewModel.Topology!.Channel(UvChannel.Uv0);

            _viewModel.ApplyCanvasSelection([uv0.PointOfPhysical(0)], UvSelectMode.Replace);
            Assert.That(_viewModel.Selection!.ToPhysical(), Is.EqualTo(new[] { 0, 2 }));

            _viewModel.Selection.Clear();
            Assert.That(_viewModel.Selection.SetFromPhysical([2]), Is.True);
            Assert.That(_viewModel.Selection.Points(), Is.EqualTo(new[] { uv0.PointOfPhysical(0) }));
        }

        [Test]
        public void Weld_OfCoincidentSplitPoints_IsAnIndependentUndoableOperation()
        {
            var original = _mesh.Geometry.VertexArray.ToArray();
            var originalIndices = _mesh.Geometry.IndexArray.ToArray();
            SelectPhysical(0, 1, 2);
            _viewModel.Split();
            var split = _mesh.Geometry.VertexArray.ToArray();
            var splitIndices = _mesh.Geometry.IndexArray.ToArray();
            SelectPhysical(0, 4);
            Assert.That(_viewModel.CanWeld, Is.True);

            Assert.That(_viewModel.Weld(), Is.True);

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(split), "the weld changed no vertex");
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(splitIndices));
            var welded = _viewModel.Topology!.Channel(UvChannel.Uv0);
            Assert.That(welded.PointCount, Is.EqualTo(5));
            Assert.That(welded.PointOfPhysical(0), Is.EqualTo(welded.PointOfPhysical(4)));
            Assert.That(_commands.UndoDescription, Is.EqualTo("Weld UV points"));

            Assert.That(_commands.TryUndo(), Is.True, "reverses the weld only");
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(split), "the split is still there");
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(splitIndices));
            var apart = _viewModel.Topology!.Channel(UvChannel.Uv0);
            Assert.That(apart.PointCount, Is.EqualTo(6));
            Assert.That(apart.PointOfPhysical(0), Is.Not.EqualTo(apart.PointOfPhysical(4)));
            Assert.That(_viewModel.Topology.LogicalOfPhysical(4), Is.EqualTo(_viewModel.Topology.LogicalOfPhysical(0)), "the copy is still the same 3D vertex");
            Assert.That(_commands.UndoDescription, Is.EqualTo("Split UV points"));

            Assert.That(_commands.TryUndo(), Is.True, "reverses the split");
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(original));
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(originalIndices));
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(4));
            Assert.That(_commands.CanUndo(), Is.False);

            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(split));
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6), "the split without the weld");

            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(split));
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(5), "welded again");
        }

        [Test]
        public void StackAndWeld_OfASinglePoint_AreRefusedAndChangeNothing()
        {
            SelectPhysical(1);

            Assert.That(_viewModel.CanWeld, Is.False);
            Assert.That(_viewModel.CanStack, Is.False);
            Assert.That(_viewModel.Weld(), Is.False);
            Assert.That(_viewModel.ErrorText, Is.Not.Empty);
            Assert.That(_viewModel.Stack(), Is.False);
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void Split_OfABowTie_KeepsTheLogicalVertexThroughUndoAndRedo()
        {
            // Two triangles that share the physical vertex 0 and nothing else. The data alone does not say that a copy of 0 is vertex 0.
            _viewModel.Dispose();
            var mesh = _scene.RootNode.AddObject(new Rmv2MeshNode(new MeshObject(new Mock<IGraphicsCardGeometry>().Object, "")
            {
                VertexArray = [Vertex(0, 0, 0.5f, 0.5f), Vertex(1, 0, 0.9f, 0.5f), Vertex(0, 1, 0.5f, 0.9f), Vertex(-1, 0, 0.1f, 0.5f), Vertex(0, -1, 0.5f, 0.1f)],
                IndexArray = [0, 1, 2, 0, 3, 4],
            }, new WeightedMaterial(), null!, null!));
            _viewModel = new UvEditorViewModel(_lock, _selection, Get<IEventHub>(), Get<IPackFileService>(), Get<LocalizationManager>(), _commands);
            Assert.That(_viewModel.TryOpen(mesh), Is.True);
            SelectPhysical(0, 1, 2);

            Assert.That(_viewModel.Split(), Is.True, _viewModel.ErrorText);
            Assert.That(mesh.Geometry.VertexArray.Length, Is.EqualTo(6));
            AssertCopyIsVertexZero();

            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(mesh.Geometry.VertexArray.Length, Is.EqualTo(5));
            Assert.That(_viewModel.Topology!.LogicalCount, Is.EqualTo(5));

            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(mesh.Geometry.VertexArray.Length, Is.EqualTo(6));
            AssertCopyIsVertexZero();
        }

        [Test]
        public void SplitThatWasNeverMoved_StaysIndependentAfterClosingAndReopeningTheUvEditor()
        {
            SelectPhysical(0, 1, 2);
            Assert.That(_viewModel.Split(), Is.True);
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6));

            _viewModel.Dispose();
            Assert.That(_lock.IsLocked, Is.False);
            using var reopened = Get<UvEditorViewModel>();
            Assert.That(reopened.TryOpen(_mesh), Is.True);

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices), "nothing was moved, the mesh is the one the split left");
            var uv0 = reopened.Topology!.Channel(UvChannel.Uv0);
            Assert.That(uv0.PointCount, Is.EqualTo(6), "the detached points are still points of their own");
            Assert.That(uv0.PointOfPhysical(4), Is.Not.EqualTo(uv0.PointOfPhysical(0)));
            Assert.That(reopened.Topology.LogicalOfPhysical(4), Is.EqualTo(reopened.Topology.LogicalOfPhysical(0)), "and still the same 3D vertex");
        }

        [Test]
        public void WeldThatDidNotMoveAnything_StaysWeldedAfterClosingAndReopeningTheUvEditor()
        {
            SelectPhysical(0, 1, 2);
            _viewModel.Split();
            SelectPhysical(0, 4);
            Assert.That(_viewModel.Weld(), Is.True);
            Assert.That(_viewModel.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(5));

            _viewModel.Dispose();
            using var reopened = Get<UvEditorViewModel>();
            Assert.That(reopened.TryOpen(_mesh), Is.True);

            Assert.That(reopened.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(5));
        }

        [Test]
        public void EditorWithoutTheMemory_GetsTheTopologyOfAnUnmovedSplitFromTheHost()
        {
            // The host keeps the topology with the edit, so the memory of the UV editor is only a fallback
            SelectPhysical(0, 1, 2);
            _viewModel.Split();
            _viewModel.Dispose();
            using var reopened = new UvEditorViewModel(_lock, _selection, Get<IEventHub>(), Get<IPackFileService>(), Get<LocalizationManager>(), _commands, new UvTopologyMemory());

            Assert.That(reopened.TryOpen(_mesh), Is.True);

            Assert.That(reopened.Topology!.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(6));
        }

        [Test]
        public void UnmovedSplit_ReadAsPlainMeshData_IsOnePointAsInAnyLoadedModel()
        {
            // What a loaded model is like: the mesh format has no room for the topology, so only the data is known
            SelectPhysical(0, 1, 2);
            _viewModel.Split();
            var geometry = _mesh.Geometry;

            var plain = UvTopology.Build(UvMeshSnapshot.Create(geometry.VertexArray, geometry.IndexArray));

            Assert.That(plain.Channel(UvChannel.Uv0).PointCount, Is.EqualTo(4), "same position, same UV and a common edge: one point");
        }

        private void AssertCopyIsVertexZero()
        {
            var topology = _viewModel.Topology!;
            Assert.That(topology.LogicalOfPhysical(5), Is.EqualTo(topology.LogicalOfPhysical(0)));
            Assert.That(topology.LogicalCount, Is.EqualTo(5));
            _viewModel.Selection!.Clear();
            Assert.That(_viewModel.Selection.SetFromPhysical([0]), Is.True);
            Assert.That(_viewModel.Selection.Count, Is.EqualTo(2), "vertex 0 in 3D is both its UV points");
        }

        private void SelectPhysical(params int[] physical)
        {
            var uv0 = _viewModel.Topology!.Channel(_viewModel.SelectedChannel);
            _viewModel.ApplyCanvasSelection(physical.Select(uv0.PointOfPhysical).Distinct(), UvSelectMode.Replace);
        }

        private T Get<T>() where T : notnull => _runner.GetRequiredServiceInCurrentEditorScope<T>();

        private static VertexPositionNormalTextureCustom Vertex(float x, float y, float u, float v) => new()
        {
            Position = new Vector4(x, y, 0, 1), Normal = Vector3.UnitZ, Tangent = Vector3.UnitX, BiNormal = Vector3.UnitY,
            TextureCoordinate = new Vector2(u, v), TextureCoordinate1 = new Vector2(u + 10, v + 10),
        };
    }
}
