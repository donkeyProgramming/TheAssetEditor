using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Interactions;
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
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.Interactions
{
    [Apartment(ApartmentState.STA)]
    public sealed class KitbashMeshEditServiceTests
    {
        private AssetEditorTestRunner _runner = null!;
        private SelectionManager _selection = null!;
        private SceneManager _scene = null!;
        private CommandManager _commands = null!;
        private KitbashMeshEditService _service = null!;
        private Rmv2MeshNode _mesh = null!;
        private Mock<IGraphicsCardGeometry> _graphics = null!;
        private VertexPositionNormalTextureCustom[] _uploadedVertices = null!;
        private ushort[] _uploadedIndices = null!;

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
            _service = Get<KitbashMeshEditService>();

            _graphics = new Mock<IGraphicsCardGeometry>();
            _graphics.Setup(context => context.RebuildVertexBuffer(It.IsAny<VertexPositionNormalTextureCustom[]>(), It.IsAny<VertexDeclaration>()))
                .Callback<VertexPositionNormalTextureCustom[], VertexDeclaration>((vertices, _) => _uploadedVertices = vertices.ToArray());
            _graphics.Setup(context => context.RebuildIndexBuffer(It.IsAny<ushort[]>()))
                .Callback<ushort[]>(indices => _uploadedIndices = indices.ToArray());

            _mesh = AddMesh(_scene.RootNode, Quad(), [0, 1, 2, 1, 3, 2]);
            _uploadedVertices = _mesh.Geometry.VertexArray.ToArray();
            _uploadedIndices = _mesh.Geometry.IndexArray.ToArray();
        }

        [TearDown]
        public void TearDown()
        {
            _selection?.Dispose();
            _scene?.Dispose();
            _runner?.Dispose();
        }

        [Test]
        public void Preview_ReplacesArraysAndUploadsBothBuffers()
        {
            using var session = Begin();
            var edit = SplitEdit();

            Assert.That(session.TryReplacePreview(edit), Is.True);

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(edit.Vertices));
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(edit.Indices));
            Assert.That(_uploadedVertices, Is.EqualTo(edit.Vertices));
            Assert.That(_uploadedIndices, Is.EqualTo(edit.Indices));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void Cancel_RestoresArraysAndBuffers()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            var indices = _mesh.Geometry.IndexArray.ToArray();
            var session = Begin();
            Assert.That(session.TryReplacePreview(SplitEdit()), Is.True);

            session.Cancel();

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(indices));
            Assert.That(_uploadedVertices, Is.EqualTo(vertices));
            Assert.That(_uploadedIndices, Is.EqualTo(indices));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void Dispose_WithoutCommit_Restores()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            using (var session = Begin())
                Assert.That(session.TryReplacePreview(SplitEdit()), Is.True);

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
        }

        [Test]
        public void Commit_IncreasingVertexCount_IsOneUndoStepThatReplays()
        {
            var beforeVertices = _mesh.Geometry.VertexArray.ToArray();
            var beforeIndices = _mesh.Geometry.IndexArray.ToArray();
            var edit = SplitEdit();
            Commit(edit);
            var afterVertices = _mesh.Geometry.VertexArray.ToArray();
            var afterIndices = _mesh.Geometry.IndexArray.ToArray();

            for (var cycle = 0; cycle < 2; cycle++)
            {
                Assert.That(_commands.TryUndo(), Is.True);
                Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(beforeVertices));
                Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(beforeIndices));
                Assert.That(_uploadedVertices, Is.EqualTo(beforeVertices));
                Assert.That(_uploadedIndices, Is.EqualTo(beforeIndices));
                Assert.That(_commands.CanUndo(), Is.False);

                Assert.That(_commands.TryRedo(), Is.True);
                Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(afterVertices));
                Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(afterIndices));
                Assert.That(_uploadedVertices, Is.EqualTo(afterVertices));
                Assert.That(_commands.CanRedo, Is.False);
            }
        }

        [Test]
        public void Commit_DecreasingVertexCount_Replays()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            Commit(new KitbashMeshEdit(before.Take(3).ToArray(), [0, 1, 2]));
            Assert.That(_mesh.Geometry.VertexCount(), Is.EqualTo(3));

            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(_mesh.Geometry.VertexCount(), Is.EqualTo(3));
            Assert.That(_uploadedVertices, Has.Length.EqualTo(3));
        }

        [Test]
        public void Commit_SameContentAsBaseline_RegistersNothing()
        {
            using var session = Begin();
            Assert.That(session.TryReplacePreview(new KitbashMeshEdit(_mesh.Geometry.VertexArray.ToArray(), _mesh.Geometry.IndexArray.ToArray())), Is.True);

            Assert.That(session.TryCommit(), Is.False);
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void Commit_WithoutPreview_RegistersNothing()
        {
            using var session = Begin();

            Assert.That(session.TryCommit(), Is.False);
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void OnlyOneSessionCanBeOpenAtATime()
        {
            var first = Begin();

            Assert.That(_service.TryBegin(_mesh, "second"), Is.Null);

            first.Cancel();
            using var third = _service.TryBegin(_mesh, "third");
            Assert.That(third, Is.Not.Null);
        }

        [Test]
        public void ClosedSession_RejectsFurtherUse()
        {
            var session = Begin();
            session.Cancel();

            Assert.That(session.TryReplacePreview(SplitEdit()), Is.False);
            Assert.That(session.TryCommit(), Is.False);
        }

        [Test]
        public void TryBegin_RefusesDetachedNonEditableAndEmptyMeshes()
        {
            var detached = new Rmv2MeshNode(new MeshObject(_graphics.Object, "") { VertexArray = Quad(), IndexArray = [0, 1, 2] }, new WeightedMaterial(), null!, null!);
            Assert.That(_service.TryBegin(detached, "detached"), Is.Null);

            _mesh.IsEditable = false;
            Assert.That(_service.TryBegin(_mesh, "locked"), Is.Null);
            _mesh.IsEditable = true;

            var empty = AddMesh(_scene.RootNode, [], []);
            Assert.That(_service.TryBegin(empty, "empty"), Is.Null);
        }

        [Test]
        public void RejectedPreviews_ChangeNothing()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            var indices = _mesh.Geometry.IndexArray.ToArray();
            using var session = Begin();

            var nan = Quad();
            nan[1].TextureCoordinate = new Vector2(float.NaN, 0);
            var infinite = Quad();
            infinite[2].Position.X = float.PositiveInfinity;

            Assert.Multiple(() =>
            {
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit(nan, [0, 1, 2])), Is.False, "NaN");
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit(infinite, [0, 1, 2])), Is.False, "Infinity");
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit(Quad(), [0, 1, 4])), Is.False, "index out of range");
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit(Quad(), [0, 1])), Is.False, "index count");
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit([], [])), Is.False, "no vertices");
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit(null!, [])), Is.False, "null vertices");
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit(Quad(), null!)), Is.False, "null indices");
                Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
                Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(indices));
            });
        }

        [Test]
        public void VertexLimit_Accepts65536AndRejects65537()
        {
            using var session = Begin();

            Assert.That(session.TryReplacePreview(Large(65536)), Is.True);
            Assert.That(_mesh.Geometry.VertexCount(), Is.EqualTo(65536));

            Assert.That(session.TryReplacePreview(Large(65537)), Is.False);
            Assert.That(_mesh.Geometry.VertexCount(), Is.EqualTo(65536));
        }

        [Test]
        public void ChangingTheVertexCount_RemovesOutOfRangeVertexSelection()
        {
            _selection.SetState(new VertexSelectionState(_mesh, 0) { SelectedVertices = [0, 3] });
            using var session = Begin();

            Assert.That(session.TryReplacePreview(new KitbashMeshEdit(Quad().Take(3).ToArray(), [0, 1, 2])), Is.True);

            var state = _selection.GetState() as VertexSelectionState;
            Assert.That(state, Is.Not.Null);
            Assert.That(state!.SelectedVertices, Is.EqualTo(new[] { 0 }));
            Assert.That(state.VertexWeights, Has.Count.EqualTo(3));
        }

        [Test]
        public void IncreasingTheVertexCount_KeepsTheSelectionAndSizesTheWeights()
        {
            _selection.SetState(new VertexSelectionState(_mesh, 0) { SelectedVertices = [0, 3] });
            using var session = Begin();

            Assert.That(session.TryReplacePreview(SplitEdit()), Is.True);

            var state = _selection.GetState() as VertexSelectionState;
            Assert.That(state!.SelectedVertices, Is.EqualTo(new[] { 0, 3 }));
            Assert.That(state.VertexWeights, Has.Count.EqualTo(5));
        }

        [Test]
        public void ChangingTheVertexCount_ClearsInvalidFaceAndEdgeSelection()
        {
            _selection.SetState(new FaceSelectionState { RenderObject = _mesh, SelectedFaces = [0, 3] });
            using (var session = Begin())
            {
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit(Quad().Take(3).ToArray(), [0, 1, 2])), Is.True);
                Assert.That((_selection.GetState() as FaceSelectionState)!.SelectedFaces, Is.EqualTo(new[] { 0 }));
            }

            _selection.SetState(new EdgeSelectionState(_mesh, [new MeshEdge(1, 3)]));
            using var edgeSession = Begin();
            Assert.That(edgeSession.TryReplacePreview(new KitbashMeshEdit(Quad().Take(3).ToArray(), [0, 1, 2])), Is.True);
            Assert.That(_selection.GetState(), Is.InstanceOf<ObjectSelectionState>());
        }

        [Test]
        public void Undo_AfterAnUnrelatedChange_DropsTheEntryInsteadOfOverwriting()
        {
            Commit(SplitEdit());
            _mesh.Geometry.VertexArray[0].Position.X += 5;
            var changed = _mesh.Geometry.VertexArray.ToArray();

            Assert.That(_commands.TryUndo(), Is.False);

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(changed));
            Assert.That(_commands.CanUndo(), Is.False);
            Assert.That(_commands.CanRedo, Is.False);
        }

        [Test]
        public void Undo_WhenTheMeshWasRemoved_DropsTheEntry()
        {
            Commit(SplitEdit());
            _mesh.Parent!.RemoveObject(_mesh);

            Assert.That(_commands.TryUndo(), Is.False);
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void Preview_AfterAnExternalChange_IsRejectedAndCommitCancels()
        {
            using var session = Begin();
            Assert.That(session.TryReplacePreview(SplitEdit()), Is.True);
            // The session's preview arrays are the live arrays, so only a replaced array can be told apart from the preview.
            var other = _mesh.Geometry.VertexArray.ToArray();
            other[0].Position.X += 5;
            _mesh.Geometry.VertexArray = other;
            var changed = _mesh.Geometry.VertexArray.ToArray();

            Assert.That(session.TryReplacePreview(SplitEdit()), Is.False);
            Assert.That(session.TryCommit(), Is.False);

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(changed));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void RebuildFailure_RestoresTheLiveArrays()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            var indices = _mesh.Geometry.IndexArray.ToArray();
            var fail = true;
            _graphics.Setup(context => context.RebuildIndexBuffer(It.IsAny<ushort[]>()))
                .Callback<ushort[]>(buffer =>
                {
                    if (fail)
                    {
                        fail = false;
                        throw new InvalidOperationException("GPU");
                    }
                    _uploadedIndices = buffer.ToArray();
                });
            using var session = Begin();

            Assert.Throws<InvalidOperationException>(() => session.TryReplacePreview(SplitEdit()));

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(indices));
            Assert.That(session.TryReplacePreview(SplitEdit()), Is.True);
        }

        private T Get<T>() where T : notnull => _runner.GetRequiredServiceInCurrentEditorScope<T>();

        [Test]
        public void Commit_WhenTheHistoryRefusesTheCommand_RestoresTheMeshAndTheToolStateAndLeavesNoStep()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            var indices = _mesh.Geometry.IndexArray.ToArray();
            _service.RememberToolState(_mesh, "baseline");
            var probe = new CommitsWhileReplaying();
            Assert.That(_commands.TryRegisterApplied(probe, hasChanges: true), Is.True);
            var session = Begin();
            Assert.That(session.TryReplacePreview(SplitEdit() with { ToolState = "preview" }), Is.True);
            probe.Session = session;

            // The history refuses a registration made while it replays, so the commit inside the replay fails.
            Assert.That(_commands.TryUndo(), Is.True);

            Assert.That(probe.Committed, Is.False);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(indices));
            Assert.That(_uploadedVertices, Is.EqualTo(vertices));
            Assert.That(_uploadedIndices, Is.EqualTo(indices));
            Assert.That(_service.ToolStateOf(_mesh), Is.EqualTo("baseline"));
            Assert.That(_commands.CanUndo(), Is.False, "no entry for the refused edit");
            Assert.That(_commands.RedoDescription, Is.EqualTo("Probe"), "only the undone probe is left to redo");

            using var next = Begin();
            Assert.That(next.TryReplacePreview(SplitEdit()), Is.True);
            Assert.That(next.TryCommit(), Is.True);
            Assert.That(_commands.CanUndo(), Is.True);
        }

        private sealed class CommitsWhileReplaying : IRedoableCommand
        {
            public IKitbashMeshEditSession? Session { get; set; }
            public bool? Committed { get; private set; }
            public string HintText => "Probe";
            public bool IsMutation => false;
            public void Execute() { }
            public void Redo() { }
            public void Undo() => Committed = Session?.TryCommit();
        }

        private IKitbashMeshEditSession Begin()
        {
            var session = _service.TryBegin(_mesh, "Test edit");
            Assert.That(session, Is.Not.Null);
            return session!;
        }

        private void Commit(KitbashMeshEdit edit)
        {
            using var session = Begin();
            Assert.That(session.TryReplacePreview(edit), Is.True);
            Assert.That(session.TryCommit(), Is.True);
        }

        /// <summary>Appends a copy of vertex 1 with a different UV and points the second triangle's first corner at it.</summary>
        private KitbashMeshEdit SplitEdit()
        {
            var vertices = Quad().Append(Vertex(1, 0, u: 0.75f)).ToArray();
            return new KitbashMeshEdit(vertices, [0, 1, 2, 4, 3, 2]);
        }

        private static KitbashMeshEdit Large(int vertexCount)
        {
            var vertices = new VertexPositionNormalTextureCustom[vertexCount];
            for (var i = 0; i < vertices.Length; i++)
                vertices[i] = Vertex(i, 0);
            return new KitbashMeshEdit(vertices, [0, 1, (ushort)(vertexCount - 1)]);
        }

        private static VertexPositionNormalTextureCustom[] Quad() =>
            [Vertex(0, 0), Vertex(1, 0), Vertex(0, 1), Vertex(1, 1)];

        private Rmv2MeshNode AddMesh(ISceneNode parent, VertexPositionNormalTextureCustom[] vertices, ushort[] indices) =>
            parent.AddObject(new Rmv2MeshNode(new MeshObject(_graphics.Object, "") { VertexArray = vertices, IndexArray = indices },
                new WeightedMaterial(), null!, null!));

        private static VertexPositionNormalTextureCustom Vertex(float x, float y, float u = 0) => new()
        {
            Position = new Vector4(x, y, 0, 1), Normal = Vector3.UnitZ, Tangent = Vector3.UnitX, BiNormal = Vector3.UnitY,
            TextureCoordinate = new Vector2(u, y),
        };
    }
}
