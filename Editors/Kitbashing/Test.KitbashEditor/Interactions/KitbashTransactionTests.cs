using System.Threading;
using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Interactions;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.Interactions
{
    [Apartment(ApartmentState.STA)]
    public sealed class KitbashTransactionTests
    {
        private AssetEditorTestRunner _runner = null!;
        private Provider _provider = null!;
        private KitbashInteractionContext _context = null!;
        private KitbashInteractionHost _host = null!;
        private SelectionManager _selection = null!;
        private SceneManager _scene = null!;
        private CommandManager _commands = null!;
        private Rmv2MeshNode _mesh = null!;
        private Mock<IGraphicsCardGeometry> _graphics = null!;
        private VertexPositionNormalTextureCustom[] _uploadedVertices = null!;
        private ushort[] _uploadedIndices = null!;

        [SetUp]
        public void SetUp()
        {
            _provider = new Provider();
            _runner = new AssetEditorTestRunner([new KitbasherPlugin()], configureServices: services =>
            {
                services.AddKitbashInteractionProvider("transactions", _ => _provider);
                services.RemoveAll<IMouseComponent>();
                services.AddScoped<IMouseComponent>(_ => Mock.Of<IMouseComponent>(mouse => mouse.GetScreenSize() == new Vector2(400, 300)));
            });
            _runner.CreateCaContainer();
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor);
            _context = _provider.Context!;
            _host = Get<KitbashInteractionHost>();
            _selection = Get<SelectionManager>();
            _scene = Get<SceneManager>();
            _commands = Get<CommandManager>();
            _graphics = new Mock<IGraphicsCardGeometry>();
            _graphics.Setup(context => context.RebuildVertexBuffer(It.IsAny<VertexPositionNormalTextureCustom[]>(), It.IsAny<VertexDeclaration>()))
                .Callback<VertexPositionNormalTextureCustom[], VertexDeclaration>((vertices, _) => _uploadedVertices = vertices.ToArray());
            _graphics.Setup(context => context.RebuildIndexBuffer(It.IsAny<ushort[]>()))
                .Callback<ushort[]>(indices => _uploadedIndices = indices.ToArray());
            var group = _scene.RootNode.AddObject(new GroupNode { ModelMatrix = Matrix.CreateScale(2) });
            _mesh = AddMesh(group, [Vertex(0, 0), Vertex(1, 0), Vertex(0, 1), Vertex(1, 1)], [0, 1, 2, 1, 3, 2]);
        }

        [TearDown]
        public void TearDown()
        {
            _host?.Dispose();
            _selection?.Dispose();
            _scene?.Dispose();
            _runner?.Dispose();
        }

        [TestCase(GeometrySelectionMode.Object, 4)]
        [TestCase(GeometrySelectionMode.Vertex, 1)]
        [TestCase(GeometrySelectionMode.Edge, 2)]
        [TestCase(GeometrySelectionMode.Face, 3)]
        public void AbsolutePreviewUsesTheRenderedWorldAndCancelRestoresCpuGpuAndBounds(GeometrySelectionMode mode, int moved)
        {
            Select(mode);
            var geometry = _mesh.Geometry;
            var before = geometry.VertexArray.ToArray();
            var originalBounds = geometry.BoundingBox;
            using var session = Begin();
            Assert.That(session.TryReplacePreview(KitbashTransformDelta.Identity with { Translation = new Vector3(8, 0, 0) }), Is.True);
            Assert.That(session.TryReplacePreview(KitbashTransformDelta.Identity with { Translation = new Vector3(4, 0, 0) }), Is.True);
            for (var i = 0; i < before.Length; i++)
            {
                var expected = before[i];
                if (i < moved)
                    expected.Position.X += 2;
                Assert.That(geometry.VertexArray[i], Is.EqualTo(expected));
            }
            Assert.That(_uploadedVertices, Is.EqualTo(geometry.VertexArray));
            Assert.That(geometry.BoundingBox.Max.X, Is.GreaterThan(originalBounds.Max.X));

            session.Cancel();
            Assert.Multiple(() =>
            {
                Assert.That(geometry.VertexArray, Is.EqualTo(before));
                Assert.That(_uploadedVertices, Is.EqualTo(before));
                Assert.That(geometry.BoundingBox, Is.EqualTo(originalBounds));
                Assert.That(_commands.CanUndo(), Is.False);
            });
        }

        [Test]
        public void NegativeScaleUpdatesWindingAndBasisAndCommitsExactlyOneReplayableChange()
        {
            Select(GeometrySelectionMode.Face);
            using (var noOp = Begin())
            {
                Assert.That(noOp.TryReplacePreview(KitbashTransformDelta.Identity), Is.True);
                Assert.That(noOp.TryCommit(), Is.False);
                Assert.That(_commands.CanUndo(), Is.False);
            }

            using var session = Begin();
            var before = _mesh.Geometry.VertexArray.ToArray();
            var originalIndices = _mesh.Geometry.IndexArray.ToArray();
            Assert.That(session.TryReplacePreview(KitbashTransformDelta.Identity with { Scale = new Vector3(-1, 1, 1) }), Is.True);
            var after = _mesh.Geometry.VertexArray.ToArray();
            Assert.That(_uploadedIndices, Is.EqualTo(new ushort[] { 0, 2, 1, 1, 3, 2 }));
            Assert.That(after[0].Tangent, Is.EqualTo(Vector3.Left));
            Assert.That(after[0].Normal, Is.EqualTo(Vector3.UnitZ));

            _graphics.Invocations.Clear();
            Assert.That(session.TryCommit(), Is.True);
            Assert.That(_graphics.Invocations, Is.Empty);
            Assert.That(_context.TryUndo(), Is.True);
            Assert.That(_commands.CanUndo(), Is.False);
            Assert.That(_uploadedVertices, Is.EqualTo(before));
            Assert.That(_uploadedIndices, Is.EqualTo(originalIndices));
            Assert.That(_context.TryRedo(), Is.True);
            Assert.That(_uploadedVertices, Is.EqualTo(after));
            Assert.That(_uploadedIndices, Is.EqualTo(new ushort[] { 0, 2, 1, 1, 3, 2 }));
        }

        [TestCase("clear")]
        [TestCase("remove")]
        [TestCase("disable")]
        public void ExternalChangesCancelThePreview(string operation)
        {
            Select(GeometrySelectionMode.Edge);
            var baseline = _mesh.Geometry.VertexArray.ToArray();
            using var session = Begin();
            Assert.That(session.TryReplacePreview(KitbashTransformDelta.Identity with { Translation = Vector3.UnitY }), Is.True);

            if (operation == "clear")
                _selection.GetState().Clear();
            else if (operation == "remove")
                _mesh.Parent.RemoveObject(_mesh);
            else
            {
                _provider.IsEnabled = false;
                _host.Update(new GameTime());
            }

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(baseline));
            Assert.That(session.TryCommit(), Is.False);
            Assert.That(_commands.CanUndo(), Is.False);
            if (operation == "disable")
            {
                var vertex = _selection.GetState<VertexSelectionState>();
                Assert.That(vertex.RenderObject, Is.SameAs(_mesh));
                Assert.That(vertex.SelectedVertices, Is.EqualTo(new[] { 0, 1 }));
            }
            else if (operation == "remove")
            {
                Assert.That(_selection.GetState().Mode, Is.EqualTo(GeometrySelectionMode.Object));
            }
        }

        [Test]
        public void SelectionPreviewModeAndHistoryUseTheSameEdgeTopology()
        {
            Select(GeometrySelectionMode.Object);
            Assert.That(_context.TrySetSelectionMode(GeometrySelectionMode.Edge), Is.True);
            Assert.That(_context.TryBeginSelection(out var selection), Is.True);
            using (selection)
            {
                var invalid = new KitbashSelectionDraft(GeometrySelectionMode.Edge, [_mesh], Edges: [new MeshEdge(0, 3)]);
                Assert.That(selection!.TryReplacePreview(invalid), Is.False);
                var picked = invalid with { Edges = [new MeshEdge(2, 1), new MeshEdge(1, 0)] };
                Assert.That(selection.TryReplacePreview(picked), Is.True);
                Assert.That(selection.TryCommit(), Is.True);
            }
            Assert.That(_context.TryGetSelectionBounds(out var bounds), Is.True);
            Assert.That(bounds.Max, Is.EqualTo(new Vector3(2, 2, 0)));
            Assert.That(_context.TryUndo(), Is.True);
            Assert.That(_selection.GetState().SelectionCount(), Is.Zero);
            Assert.That(_context.TryRedo(), Is.True);
            Assert.That(_context.GetSelection().Edges, Has.Count.EqualTo(2));

            Assert.That(_context.TrySetSelectionMode(GeometrySelectionMode.Object), Is.True);
            _provider.IsEnabled = false;
            _host.Update(new GameTime());
            _commands.Undo();
            Assert.That(_selection.GetState<VertexSelectionState>().SelectedVertices, Is.EqualTo(new[] { 0, 1, 2 }));
        }

        [TestCase(KitbashSelectionShape.Box)]
        [TestCase(KitbashSelectionShape.Circle)]
        [TestCase(KitbashSelectionShape.Lasso)]
        public void RegionSelectionCanIncludeOccludedAndBackFacingGeometry(KitbashSelectionShape shape)
        {
            _mesh.Parent.RemoveObject(_mesh);
            _mesh = AddMesh(_scene.RootNode,
                [Vertex(-0.5f, -0.5f, 0.2f), Vertex(0.5f, -0.5f, 0.2f), Vertex(-0.5f, 0.5f, 0.2f),
                 Vertex(-0.5f, -0.5f, 0.7f), Vertex(0.5f, -0.5f, 0.7f), Vertex(-0.5f, 0.5f, 0.7f)],
                [0, 2, 1, 3, 4, 5]);
            Select(GeometrySelectionMode.Face);
            var camera = Get<ArcBallCamera>();
            camera.ViewMatrixOverride = Matrix.Identity;
            camera.ProjectionMatrixOverride = Matrix.Identity;
            var query = shape == KitbashSelectionShape.Circle
                ? new KitbashSelectionQuery(shape, new Vector2(200, 150), Radius: 160)
                : new KitbashSelectionQuery(shape, new Vector2(50, 50), new Vector2(350, 250),
                    Polygon: [new(50, 50), new(350, 50), new(350, 250), new(50, 250)]);

            Assert.That(_context.TryPickSelection(query, out var visible), Is.True);
            Assert.That(visible.Indices, Is.EqualTo(new[] { 0 }));
            Assert.That(_context.TryPickSelection(query with { XRay = true }, out var through), Is.True);
            Assert.That(through.Indices, Is.EqualTo(new[] { 0, 3 }));
        }

        private T Get<T>() => _runner.GetRequiredServiceInCurrentEditorScope<T>();

        private void Select(GeometrySelectionMode mode)
        {
            ISelectionState state = mode switch
            {
                GeometrySelectionMode.Vertex => new VertexSelectionState(_mesh, 0) { SelectedVertices = [0] },
                GeometrySelectionMode.Edge => new EdgeSelectionState(_mesh, [new MeshEdge(0, 1)]),
                GeometrySelectionMode.Face => new FaceSelectionState { RenderObject = _mesh, SelectedFaces = [0] },
                _ => new ObjectSelectionState(),
            };
            if (state is ObjectSelectionState objects)
                objects.ModifySelection([_mesh], onlyRemove: false);
            _selection.SetState(state);
        }

        private IKitbashTransformSession Begin()
        {
            Assert.That(_context.TryBeginTransform(new KitbashTransformRequest(Vector3.Zero), out var session), Is.True);
            return session!;
        }

        private Rmv2MeshNode AddMesh(ISceneNode parent, VertexPositionNormalTextureCustom[] vertices, ushort[] indices) =>
            parent.AddObject(new Rmv2MeshNode(new MeshObject(_graphics.Object, "") { VertexArray = vertices, IndexArray = indices },
                new WeightedMaterial(), null!, null!));

        private static VertexPositionNormalTextureCustom Vertex(float x, float y, float z = 0) => new()
        {
            Position = new Vector4(x, y, z, 1), Normal = Vector3.UnitZ, Tangent = Vector3.UnitX, BiNormal = Vector3.UnitY,
        };

        private sealed class Provider : IKitbashInteractionProvider
        {
            public string Id => "transactions";
            public bool IsEnabled { get; set; } = true;
            public KitbashInteractionContext? Context { get; private set; }

            public IKitbashInteraction Create(KitbashInteractionContext context)
            {
                Context = context;
                return new Interaction();
            }
        }

        private sealed class Interaction : IKitbashInteraction
        {
            public bool TryHandleInput(in KitbashInputEvent input) => false;
            public bool TryBeginHandleDrag(in KitbashHandleHit hit) => false;
            public void Update(in KitbashViewportFrame frame) { }
            public void BuildOverlay(KitbashOverlayBuilder overlay) { }
            public void OnInterrupted(KitbashInterruption reason) { }
            public void Dispose() { }
        }
    }
}
