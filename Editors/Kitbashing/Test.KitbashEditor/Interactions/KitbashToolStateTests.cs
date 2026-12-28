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
using Moq;
using Shared.Core.Commands;
using Shared.Core.Events;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Test.TestingUtility.Shared;

namespace Test.KitbashEditor.Interactions
{
    /// <summary>The state a tool keeps with a mesh edit: written, undone and redone together with the arrays, and never half written.</summary>
    [Apartment(ApartmentState.STA)]
    public sealed class KitbashToolStateTests
    {
        private AssetEditorTestRunner _runner = null!;
        private SelectionManager _selection = null!;
        private SceneManager _scene = null!;
        private CommandManager _commands = null!;
        private KitbashToolLock _lock = null!;
        private Rmv2MeshNode _mesh = null!;
        private Rmv2MeshNode _other = null!;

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
            _mesh = AddMesh();
            _other = AddMesh();
        }

        [TearDown]
        public void TearDown()
        {
            _lock?.Dispose();
            _selection?.Dispose();
            _scene?.Dispose();
            _runner?.Dispose();
        }

        [Test]
        public void StateOnly_IsAnEditWithItsOwnUndoStep_AndTheArraysStayAsTheyAre()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            var indices = _mesh.Geometry.IndexArray.ToArray();
            using var lease = _lock.TryAcquire(_mesh)!;
            lease.RememberToolState("before");

            Assert.That(lease.TryApplyEdit("State edit", new KitbashMeshEdit(vertices.ToArray(), indices.ToArray()) { ToolState = "after" }), Is.True);

            Assert.That(lease.ToolState, Is.EqualTo("after"));
            Assert.That(_commands.UndoDescription, Is.EqualTo("State edit"));
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(lease.ToolState, Is.EqualTo("before"));
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(indices));
            Assert.That(_commands.CanUndo(), Is.False);
            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(lease.ToolState, Is.EqualTo("after"));
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
        }

        [Test]
        public void EditThatSaysNothingAboutTheState_KeepsItWhenTheArraysAreTheSame_AndLeavesNoStep()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            using var lease = _lock.TryAcquire(_mesh)!;
            lease.RememberToolState("state");

            Assert.That(lease.TryApplyEdit("No change", new KitbashMeshEdit(vertices.ToArray(), _mesh.Geometry.IndexArray.ToArray())), Is.False, "nothing to commit");

            Assert.That(lease.ToolState, Is.EqualTo("state"));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void EditThatChangesTheArraysAndSaysNothingAboutTheState_DropsItAndUndoBringsItBack()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            using var lease = _lock.TryAcquire(_mesh)!;
            lease.RememberToolState("state");
            var moved = vertices.ToArray();
            moved[0].TextureCoordinate += new Vector2(1, 0);

            Assert.That(lease.TryApplyEdit("Move", new KitbashMeshEdit(moved, _mesh.Geometry.IndexArray.ToArray())), Is.True);

            Assert.That(lease.ToolState, Is.Null, "the state described arrays that are gone");
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(lease.ToolState, Is.EqualTo("state"));
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
        }

        [Test]
        public void CancelledPreview_LeavesTheStateAndTheHistoryAlone()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            using var lease = _lock.TryAcquire(_mesh)!;
            lease.RememberToolState("before");

            var session = lease.TryBeginEdit("Edit")!;
            Assert.That(session.TryReplacePreview(new KitbashMeshEdit(vertices.ToArray(), _mesh.Geometry.IndexArray.ToArray()) { ToolState = "preview" }), Is.True);
            session.Cancel();
            session.Dispose();

            Assert.That(lease.ToolState, Is.EqualTo("before"));
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void RefusedPreview_LeavesTheStateAndTheArraysAlone()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            using var lease = _lock.TryAcquire(_mesh)!;
            lease.RememberToolState("before");
            var invalid = vertices.ToArray();
            invalid[0].TextureCoordinate = new Vector2(float.NaN, 0);

            using (var session = lease.TryBeginEdit("Edit")!)
            {
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit(invalid, _mesh.Geometry.IndexArray.ToArray()) { ToolState = "invalid" }), Is.False);
                Assert.That(session.TryCommit(), Is.False, "nothing was previewed, so nothing is committed");
            }

            Assert.That(lease.ToolState, Is.EqualTo("before"));
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void ToolState_BelongsToTheMeshInstance()
        {
            var lease = _lock.TryAcquire(_mesh)!;
            lease.RememberToolState("state of the first mesh");
            lease.Dispose();

            using var otherLease = _lock.TryAcquire(_other)!;
            Assert.That(otherLease.ToolState, Is.Null, "identical arrays, another mesh");
        }

        [Test]
        public void ToolState_IsNotOfferedForArraysThatAreNotTheOnesItWasKeptFor()
        {
            using var lease = _lock.TryAcquire(_mesh)!;
            lease.RememberToolState("state");

            var changed = _mesh.Geometry.VertexArray.ToArray();
            changed[1].Position += new Vector4(1, 0, 0, 0);
            _mesh.Geometry.VertexArray = changed;

            Assert.That(lease.ToolState, Is.Null);
        }

        [Test]
        public void RememberToolState_DoesNotReplaceAStateThatIsThere_AndIsNotInTheHistory()
        {
            using var lease = _lock.TryAcquire(_mesh)!;

            lease.RememberToolState("first");
            lease.RememberToolState("second");

            Assert.That(lease.ToolState, Is.EqualTo("first"));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        private T Get<T>() where T : notnull => _runner.GetRequiredServiceInCurrentEditorScope<T>();

        private Rmv2MeshNode AddMesh() =>
            _scene.RootNode.AddObject(new Rmv2MeshNode(new MeshObject(Mock.Of<IGraphicsCardGeometry>(), "")
            {
                VertexArray = [Vertex(0, 0), Vertex(1, 0), Vertex(0, 1), Vertex(1, 1)],
                IndexArray = [0, 1, 2, 1, 3, 2],
            }, new WeightedMaterial(), null!, null!));

        private static VertexPositionNormalTextureCustom Vertex(float x, float y) => new()
        {
            Position = new Vector4(x, y, 0, 1), Normal = Vector3.UnitZ, Tangent = Vector3.UnitX, BiNormal = Vector3.UnitY,
            TextureCoordinate = new Vector2(x, y),
        };
    }
}
