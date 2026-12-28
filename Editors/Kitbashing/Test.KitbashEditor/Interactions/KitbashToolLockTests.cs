using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Interactions;
using Editors.KitbasherEditor.UiCommands;
using Editors.KitbasherEditor.UvEditor;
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
    [Apartment(ApartmentState.STA)]
    public sealed class KitbashToolLockTests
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
        public void Acquire_PinsVertexSelectionToTheMeshAndRefusesASecondLease()
        {
            var changes = 0;
            _lock.Changed += () => changes++;

            using var lease = _lock.TryAcquire(_mesh, "test");

            Assert.That(lease, Is.Not.Null);
            Assert.That(lease!.IsActive, Is.True);
            Assert.That(_lock.IsLocked, Is.True);
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(_selection.GetState(), Is.TypeOf<VertexSelectionState>());
            Assert.That(_selection.GetState().GetSingleSelectedObject(), Is.SameAs(_mesh));
            Assert.That(_lock.TryAcquire(_other, "second"), Is.Null);
        }

        [Test]
        public void Release_UnlocksAndSelectsTheMeshInObjectMode()
        {
            var lease = _lock.TryAcquire(_mesh, "test")!;
            var ended = 0;
            lease.Ended += _ => ended++;

            lease.Dispose();

            Assert.That(_lock.IsLocked, Is.False);
            Assert.That(lease.IsActive, Is.False);
            Assert.That(ended, Is.Zero);
            Assert.That(_selection.GetState(), Is.TypeOf<ObjectSelectionState>());
            Assert.That(_selection.GetState().GetSingleSelectedObject(), Is.SameAs(_mesh));
            Assert.That(_lock.TryAcquire(_other, "again"), Is.Not.Null);
        }

        [Test]
        public void WhileLocked_OtherSelectionsAreIgnoredAndTheLeasedMeshIsAccepted()
        {
            using var lease = _lock.TryAcquire(_mesh, "test");

            var objects = new ObjectSelectionState();
            objects.ModifySelectionSingleObject(_other, onlyRemove: false);
            _selection.SetState(objects);
            Assert.That(_selection.GetState(), Is.TypeOf<VertexSelectionState>());

            _selection.SetState(new VertexSelectionState(_other, 0));
            Assert.That(_selection.GetState().GetSingleSelectedObject(), Is.SameAs(_mesh));

            var own = new VertexSelectionState(_mesh, 0);
            _selection.SetState(own);
            Assert.That(_selection.GetState(), Is.SameAs(own));
        }

        [Test]
        public void WhileLocked_CommandsAreVetoedAndUndoStopsAtTheLease()
        {
            var before = new Mock<IAeUndoCommandCommand>();
            before.Setup(x => x.HintText).Returns("before");
            _commands.ExecuteCommand(before.Object);
            Assert.That(_commands.CanUndo(), Is.True);

            using (_lock.TryAcquire(_mesh, "test"))
            {
                var refused = new Mock<IAeUndoCommandCommand>();
                _commands.ExecuteCommand(refused.Object);

                refused.Verify(x => x.Execute(), Times.Never);
                Assert.That(_commands.CanUndo(), Is.False);
            }

            Assert.That(_commands.CanUndo(), Is.True);
        }

        [Test]
        public void MenuActions_AreBlockedExceptTheOnesThatStillMakeSense()
        {
            Assert.That(_lock.ActionOverride(typeof(DeleteObjectCommand)), Is.Null);

            using var lease = _lock.TryAcquire(_mesh, "test");

            Assert.That(_lock.ActionOverride(typeof(DeleteObjectCommand)), Is.False);
            Assert.That(_lock.ActionOverride(typeof(ObjectSelectionModeCommand)), Is.False);
            Assert.That(_lock.ActionOverride(typeof(UndoCommand)), Is.Null);
            Assert.That(_lock.ActionOverride(typeof(OpenUvEditorCommand)), Is.True);
        }

        [Test]
        public void RemovingTheMeshEndsTheLeaseAndFreesEverything()
        {
            var lease = _lock.TryAcquire(_mesh, "test")!;
            KitbashToolLeaseEnd? reason = null;
            lease.Ended += r => reason = r;

            _mesh.Parent!.RemoveObject(_mesh);

            Assert.That(reason, Is.EqualTo(KitbashToolLeaseEnd.MeshRemoved));
            Assert.That(_lock.IsLocked, Is.False);
            Assert.That(lease.IsActive, Is.False);
            Assert.That(_selection.GetState(), Is.TypeOf<ObjectSelectionState>());
            Assert.That(_selection.GetState().SelectionCount(), Is.Zero);
            Assert.That(_lock.TryAcquire(_other, "next"), Is.Not.Null);
        }

        [Test]
        public void RemovingAnotherMeshKeepsTheLease()
        {
            var lease = _lock.TryAcquire(_mesh, "test")!;

            _other.Parent!.RemoveObject(_other);

            Assert.That(lease.IsActive, Is.True);
            Assert.That(_lock.IsLocked, Is.True);
        }

        [Test]
        public void ClosingTheEditorEndsTheLease()
        {
            var lease = _lock.TryAcquire(_mesh, "test")!;
            KitbashToolLeaseEnd? reason = null;
            lease.Ended += r => reason = r;

            _lock.Dispose();

            Assert.That(reason, Is.EqualTo(KitbashToolLeaseEnd.EditorClosed));
            Assert.That(_lock.IsLocked, Is.False);
            lease.Dispose();
        }

        [Test]
        public void MeshThatIsNotInTheSceneCannotBeLeased()
        {
            var loose = new Rmv2MeshNode(new MeshObject(Mock.Of<IGraphicsCardGeometry>(), "") { VertexArray = Quad(), IndexArray = [0, 1, 2] },
                new WeightedMaterial(), null!, null!);

            Assert.That(_lock.TryAcquire(loose, "test"), Is.Null);
            Assert.That(_lock.IsLocked, Is.False);
            Assert.That(_commands.TryLock(_ => true), Is.Not.Null);
        }

        private T Get<T>() where T : notnull => _runner.GetRequiredServiceInCurrentEditorScope<T>();

        private static VertexPositionNormalTextureCustom[] Quad() =>
            [Vertex(0, 0), Vertex(1, 0), Vertex(0, 1), Vertex(1, 1)];

        private Rmv2MeshNode AddMesh() =>
            _scene.RootNode.AddObject(new Rmv2MeshNode(new MeshObject(Mock.Of<IGraphicsCardGeometry>(), "") { VertexArray = Quad(), IndexArray = [0, 1, 2, 1, 3, 2] },
                new WeightedMaterial(), null!, null!));

        private static VertexPositionNormalTextureCustom Vertex(float x, float y) => new()
        {
            Position = new Vector4(x, y, 0, 1), Normal = Vector3.UnitZ, Tangent = Vector3.UnitX, BiNormal = Vector3.UnitY,
            TextureCoordinate = new Vector2(x, y),
        };
    }
}
