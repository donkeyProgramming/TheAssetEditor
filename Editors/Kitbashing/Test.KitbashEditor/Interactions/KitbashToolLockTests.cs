using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Interactions;
using Editors.KitbasherEditor.UiCommands;
using Editors.KitbasherEditor.UvEditor;
using GameWorld.Core.Commands.Vertex;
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

            using var lease = _lock.TryAcquire(_mesh);

            Assert.That(lease, Is.Not.Null);
            Assert.That(lease!.IsActive, Is.True);
            Assert.That(_lock.IsLocked, Is.True);
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(_selection.GetState(), Is.TypeOf<VertexSelectionState>());
            Assert.That(_selection.GetState().GetSingleSelectedObject(), Is.SameAs(_mesh));
            Assert.That(_lock.TryAcquire(_other), Is.Null);
        }

        [Test]
        public void Release_UnlocksAndSelectsTheMeshInObjectMode()
        {
            var lease = _lock.TryAcquire(_mesh)!;
            var ended = 0;
            lease.Ended += _ => ended++;

            lease.Dispose();

            Assert.That(_lock.IsLocked, Is.False);
            Assert.That(lease.IsActive, Is.False);
            Assert.That(ended, Is.Zero);
            Assert.That(_selection.GetState(), Is.TypeOf<ObjectSelectionState>());
            Assert.That(_selection.GetState().GetSingleSelectedObject(), Is.SameAs(_mesh));
            Assert.That(_lock.TryAcquire(_other), Is.Not.Null);
        }

        [Test]
        public void WhileLocked_OtherSelectionsAreIgnoredAndTheLeasedMeshIsAccepted()
        {
            using var lease = _lock.TryAcquire(_mesh);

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

            using (_lock.TryAcquire(_mesh))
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

            using var lease = _lock.TryAcquire(_mesh);

            Assert.That(_lock.ActionOverride(typeof(DeleteObjectCommand)), Is.False);
            Assert.That(_lock.ActionOverride(typeof(ObjectSelectionModeCommand)), Is.False);
            Assert.That(_lock.ActionOverride(typeof(UndoCommand)), Is.Null);
            Assert.That(_lock.ActionOverride(typeof(OpenUvEditorCommand)), Is.True);
        }

        [Test]
        public void RemovingTheMeshEndsTheLeaseAndFreesEverything()
        {
            var lease = _lock.TryAcquire(_mesh)!;
            KitbashToolLeaseEnd? reason = null;
            lease.Ended += r => reason = r;

            _mesh.Parent!.RemoveObject(_mesh);

            Assert.That(reason, Is.EqualTo(KitbashToolLeaseEnd.MeshRemoved));
            Assert.That(_lock.IsLocked, Is.False);
            Assert.That(lease.IsActive, Is.False);
            Assert.That(_selection.GetState(), Is.TypeOf<ObjectSelectionState>());
            Assert.That(_selection.GetState().SelectionCount(), Is.Zero);
            Assert.That(_lock.TryAcquire(_other), Is.Not.Null);
        }

        [Test]
        public void RemovingAnotherMeshKeepsTheLease()
        {
            var lease = _lock.TryAcquire(_mesh)!;

            _other.Parent!.RemoveObject(_other);

            Assert.That(lease.IsActive, Is.True);
            Assert.That(_lock.IsLocked, Is.True);
        }

        [Test]
        public void ClosingTheEditorEndsTheLease()
        {
            var lease = _lock.TryAcquire(_mesh)!;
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

            Assert.That(_lock.TryAcquire(loose), Is.Null);
            Assert.That(_lock.IsLocked, Is.False);
            Assert.That(_commands.TryLock(_ => true), Is.Not.Null);
        }

        [Test]
        public void ViewportSelectionDuringTheLease_KeepsTheRedoOfAnEarlierEdit()
        {
            var earlier = RedoableEditThatWasUndone();

            using (_lock.TryAcquire(_mesh))
            {
                Assert.That(_commands.CanRedo, Is.False, "redo of the document is not offered while the tool owns it");
                SelectVertices(0, 1);
                SelectVertices(2);
                SelectVertices([1], add: false, remove: true);
            }

            Assert.That(_commands.CanRedo, Is.True);
            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(earlier.Applied, Is.True, "the earlier edit is back");
        }

        [Test]
        public void CancelledUvTransaction_AndSelection_KeepTheRedoOfAnEarlierEdit()
        {
            var earlier = RedoableEditThatWasUndone();
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            var indices = _mesh.Geometry.IndexArray.ToArray();

            using (var lease = _lock.TryAcquire(_mesh)!)
            {
                SelectVertices(0);
                var session = lease.TryBeginEdit("edit")!;
                var moved = vertices.ToArray();
                moved[0].TextureCoordinate += new Vector2(1, 0);
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit(moved, indices)), Is.True);
                session.Cancel();
                session.Dispose();
            }

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(_commands.UndoDescription, Is.EqualTo("Select Vertex"), "only the selection was recorded");
            Assert.That(_commands.CanRedo, Is.True);
            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(earlier.Applied, Is.True);
        }

        [Test]
        public void UvEditThatIsKept_StaysInTheHistoryAndEndsTheOldRedo()
        {
            var earlier = RedoableEditThatWasUndone();
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            var indices = _mesh.Geometry.IndexArray.ToArray();

            using (var lease = _lock.TryAcquire(_mesh)!)
            {
                SelectVertices(0);
                var moved = vertices.ToArray();
                moved[0].TextureCoordinate += new Vector2(1, 0);
                Assert.That(lease.TryApplyEdit("edit", new KitbashMeshEdit(moved, indices)), Is.True);
            }

            Assert.That(_commands.CanRedo, Is.False, "a real change to the mesh ends the redo of the earlier edit");
            Assert.That(_commands.CanUndo(), Is.True);
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_commands.TryUndo(), Is.True, "the selection");
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices), "the UV edit is undone");
            Assert.That(earlier.Applied, Is.False);
        }

        [Test]
        public void LeaseEndedBecauseTheMeshWasRemoved_DoesNotDropTheRedoOfAnEarlierEdit()
        {
            var earlier = RedoableEditThatWasUndone();
            var lease = _lock.TryAcquire(_mesh)!;
            SelectVertices(0);

            _mesh.Parent!.RemoveObject(_mesh);

            Assert.That(lease.IsActive, Is.False);
            Assert.That(_lock.IsLocked, Is.False);
            var probe = _commands.TryLock(_ => true);
            Assert.That(probe, Is.Not.Null, "no stale lock is left");
            probe!.Dispose();
            Assert.That(_commands.CanRedo, Is.True);
            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(earlier.Applied, Is.True);
        }

        [Test]
        public void ClosingTheEditorWithAViewportSelection_ReleasesTheHistory()
        {
            var earlier = RedoableEditThatWasUndone();
            var lease = _lock.TryAcquire(_mesh)!;
            SelectVertices(0);

            _lock.Dispose();

            Assert.That(_lock.IsLocked, Is.False);
            Assert.That(_commands.CanRedo, Is.True);
            Assert.That(earlier.Applied, Is.False);
            lease.Dispose();
        }

        [Test]
        public void ViewportSelectionDuringTheLease_IsNotAMutationOfTheDocument()
        {
            RedoableEditThatWasUndone();

            using (_lock.TryAcquire(_mesh))
                SelectVertices(0, 1);

            Assert.That(_commands.LatestMutation, Is.Null, "the selection is the only thing that was recorded, and it does not change the document");
        }

        [Test]
        public void CancelledPreview_LeavesTheHistoryAsItWas()
        {
            RedoableEditThatWasUndone();
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            var indices = _mesh.Geometry.IndexArray.ToArray();

            using (var lease = _lock.TryAcquire(_mesh)!)
            {
                var session = lease.TryBeginEdit("edit")!;
                var moved = vertices.ToArray();
                moved[0].TextureCoordinate += new Vector2(1, 0);
                Assert.That(session.TryReplacePreview(new KitbashMeshEdit(moved, indices)), Is.True);
                session.Cancel();
                session.Dispose();

                Assert.That(_commands.CanUndo(), Is.False, "nothing was recorded");
            }

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(_commands.CanUndo(), Is.False);
            Assert.That(_commands.CanRedo, Is.True, "the redo of the earlier edit is back");
        }

        [Test]
        public void RefusedCommandsDuringTheLease_LeaveTheHistoryAsItWas()
        {
            var earlier = RedoableEditThatWasUndone();
            var refused = new Mock<IAeUndoCommandCommand>();
            refused.Setup(x => x.HintText).Returns("refused");

            using (_lock.TryAcquire(_mesh))
            {
                _commands.ExecuteCommand(refused.Object);
                _commands.TryRegisterApplied(new EarlierEdit(), hasChanges: false);
            }

            refused.Verify(x => x.Execute(), Times.Never);
            Assert.That(_commands.CanUndo(), Is.False);
            Assert.That(_commands.CanRedo, Is.True);
            Assert.That(_commands.TryRedo(), Is.True);
            Assert.That(earlier.Applied, Is.True);
        }

        [Test]
        public void Release_RestoresTheObjectSelectionTheUserHad()
        {
            var objects = new ObjectSelectionState();
            objects.ModifySelectionSingleObject(_other, onlyRemove: false);
            _selection.SetState(objects);

            _lock.TryAcquire(_mesh)!.Dispose();

            Assert.That(_selection.GetState(), Is.TypeOf<ObjectSelectionState>());
            Assert.That(_selection.GetState().GetSingleSelectedObject(), Is.SameAs(_other));
        }

        [Test]
        public void Release_RestoresTheSelectionModeTheUserHad()
        {
            _selection.SetState(new VertexSelectionState(_other, 0));

            _lock.TryAcquire(_mesh)!.Dispose();

            Assert.That(_selection.GetState(), Is.TypeOf<VertexSelectionState>());
            Assert.That(_selection.GetState().GetSingleSelectedObject(), Is.SameAs(_other));
        }

        [Test]
        public void Release_SelectsTheMesh_WhenTheEarlierSelectionIsGone()
        {
            var objects = new ObjectSelectionState();
            objects.ModifySelectionSingleObject(_other, onlyRemove: false);
            _selection.SetState(objects);
            var lease = _lock.TryAcquire(_mesh)!;
            _other.Parent!.RemoveObject(_other);

            lease.Dispose();

            Assert.That(_selection.GetState(), Is.TypeOf<ObjectSelectionState>());
            Assert.That(_selection.GetState().GetSingleSelectedObject(), Is.SameAs(_mesh));
        }

        [Test]
        public void Release_DoesNotGiveBackAnEarlierSelectionOfTheMeshThatWasRemoved()
        {
            _selection.SetState(new VertexSelectionState(_mesh, 0));
            var lease = _lock.TryAcquire(_mesh)!;

            _mesh.Parent!.RemoveObject(_mesh);

            Assert.That(lease.IsActive, Is.False);
            Assert.That(_selection.GetState(), Is.TypeOf<ObjectSelectionState>());
            Assert.That(_selection.GetState().SelectionCount(), Is.Zero, "no reference to a node that is no longer in the scene");
        }

        private EarlierEdit RedoableEditThatWasUndone()
        {
            var earlier = new EarlierEdit();
            Assert.That(_commands.TryRegisterApplied(earlier, hasChanges: true), Is.True);
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_commands.CanRedo, Is.True);
            Assert.That(earlier.Applied, Is.False);
            return earlier;
        }

        private void SelectVertices(params int[] vertices) => SelectVertices(vertices, add: false, remove: false);

        private void SelectVertices(IEnumerable<int> vertices, bool add, bool remove) =>
            Get<IUiCommandFactory>().CreateWithBuilder<VertexSelectionCommand>().Configure(x => x.Configure(vertices.ToList(), add, remove)).BuildAndExecute();

        private sealed class EarlierEdit : IRedoableCommand
        {
            public bool Applied { get; private set; } = true;
            public string HintText => "Earlier edit";
            public bool IsMutation => true;
            public void Execute() => Applied = true;
            public void Undo() => Applied = false;
            public void Redo() => Applied = true;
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
