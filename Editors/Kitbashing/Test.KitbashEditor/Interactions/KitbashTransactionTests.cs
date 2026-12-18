using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Core.MenuBarViews;
using Editors.KitbasherEditor.Interactions;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Moq;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.ErrorHandling;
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

        [TestCase(GeometrySelectionMode.Object, 4)]
        [TestCase(GeometrySelectionMode.Vertex, 1)]
        [TestCase(GeometrySelectionMode.Edge, 2)]
        [TestCase(GeometrySelectionMode.Face, 3)]
        public void ConsecutiveTransformsReplayInEverySelectionMode(GeometrySelectionMode mode, int moved)
        {
            Select(mode);
            var geometry = _mesh.Geometry;
            var before = geometry.VertexArray.ToArray();
            Commit(KitbashTransformDelta.Identity with { Translation = 2 * Vector3.UnitX });
            var first = geometry.VertexArray.ToArray();
            Commit(KitbashTransformDelta.Identity with { Translation = 4 * Vector3.UnitY });
            var second = geometry.VertexArray.ToArray();

            for (var i = 0; i < before.Length; i++)
            {
                var expected = i < moved ? before[i].Position3() + new Vector3(1, 2, 0) : before[i].Position3();
                Assert.That(second[i].Position3(), Is.EqualTo(expected));
            }

            for (var cycle = 0; cycle < 2; cycle++)
            {
                Assert.That(_context.TryUndo(), Is.True);
                Assert.That(_uploadedVertices, Is.EqualTo(first));
                Assert.That(_context.TryUndo(), Is.True);
                Assert.That(_uploadedVertices, Is.EqualTo(before));
                using (var noOp = Begin())
                {
                    Assert.That(noOp.TryReplacePreview(KitbashTransformDelta.Identity), Is.True);
                    Assert.That(noOp.TryCommit(), Is.False);
                }
                Assert.That(_commands.CanUndo(), Is.False);
                Assert.That(_context.TryRedo(), Is.True);
                Assert.That(_uploadedVertices, Is.EqualTo(first));
                Assert.That(_context.TryRedo(), Is.True);
                Assert.That(_uploadedVertices, Is.EqualTo(second));
                Assert.That(_commands.CanRedo, Is.False);
            }
        }

        [Test]
        public void ReplayPreservesUnselectedVerticesAndOtherFieldsOnSelectedVertices()
        {
            Select(GeometrySelectionMode.Vertex);
            var geometry = _mesh.Geometry;
            var original = geometry.VertexArray[0].Position3();
            Commit(KitbashTransformDelta.Identity with { Translation = 2 * Vector3.UnitX });
            var translated = geometry.VertexArray[0].Position3();

            geometry.VertexArray[0].TextureCoordinate = new Vector2(0.25f, 0.75f);
            geometry.VertexArray[0].Normal = Vector3.Up;
            geometry.VertexArray[0].Position.W = 2;
            geometry.VertexArray[3].Position.Y = 9;
            var preserved = geometry.VertexArray.ToArray();

            Assert.That(_context.TryUndo(), Is.True);
            var expected = preserved.ToArray();
            expected[0].Position = new Vector4(original, 2);
            Assert.That(geometry.VertexArray, Is.EqualTo(expected));
            Assert.That(_uploadedVertices, Is.EqualTo(expected));
            Assert.That(_context.TryRedo(), Is.True);
            Assert.That(geometry.VertexArray[0].Position3(), Is.EqualTo(translated));
            Assert.That(_uploadedVertices, Is.EqualTo(preserved));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ReplayThatNoLongerFitsAMeshWritesNothingAndIsDropped(bool undo)
        {
            var other = AddMesh(_scene.RootNode, [Vertex(1, 0), Vertex(2, 0), Vertex(1, 1)], [0, 1, 2]);
            Select(GeometrySelectionMode.Vertex);
            var original = _mesh.Geometry.VertexArray.ToArray();
            Commit(KitbashTransformDelta.Identity with { Translation = 2 * Vector3.UnitZ });
            var first = _mesh.Geometry.VertexArray.ToArray();
            SelectObjects(_mesh, other);
            Commit(KitbashTransformDelta.Identity with { Translation = 2 * Vector3.UnitX });
            if (!undo)
                Assert.That(_context.TryUndo(), Is.True);
            var current = _mesh.Geometry.VertexArray.ToArray();

            other.Geometry.IndexArray[0] = 2;
            var otherVertices = other.Geometry.VertexArray.ToArray();
            _graphics.Invocations.Clear();
            Assert.That(undo ? _context.TryUndo() : _context.TryRedo(), Is.False);
            Assert.That(_graphics.Invocations, Is.Empty);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(current));
            Assert.That(other.Geometry.VertexArray, Is.EqualTo(otherVertices));
            Assert.That(_commands.CanRedo, Is.False);

            // The transform before it can still be undone.
            Assert.That(_context.TryUndo(), Is.True);
            Assert.That(_mesh.Geometry.VertexArray[0].Position3(), Is.EqualTo(original[0].Position3()));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [TestCase(GeometrySelectionMode.Object, false)]
        [TestCase(GeometrySelectionMode.Object, true)]
        [TestCase(GeometrySelectionMode.Vertex, false)]
        [TestCase(GeometrySelectionMode.Vertex, true)]
        public void TransformsCanBeUndoneAfterUndoingANativeGizmoDrag(GeometrySelectionMode mode, bool rotate)
        {
            for (var i = 0; i < 4; i++)
                _mesh.Geometry.VertexArray[i] = Vertex(0.37f + 0.13f * i, 0.71f - 0.19f * i, 0.23f * i);
            if (mode == GeometrySelectionMode.Object)
                SelectObjects(_mesh);
            else
            {
                var vertices = new VertexSelectionState(_mesh, 0);
                vertices.ModifySelection([0, 1, 2], onlyRemove: false);
                _selection.SetState(vertices);
            }

            var original = Positions();
            Commit(KitbashTransformDelta.Identity with { Translation = new Vector3(0.1f, 0.2f, 0.3f) });
            Commit(KitbashTransformDelta.Identity with { Translation = new Vector3(0.7f, 0.1f, 0.4f) });
            var committed = Positions();

            var gizmo = TransformGizmoWrapper.CreateFromSelectionState(_selection.GetState(), Get<IUiCommandFactory>(), Get<IScopedLogger>());
            gizmo.Start(_commands);
            for (var i = 0; i < 25; i++)
            {
                if (rotate)
                    gizmo.GizmoRotateEvent(Matrix.CreateRotationZ(0.02f), PivotType.ObjectCenter);
                else
                    gizmo.GizmoTranslateEvent(new Vector3(0.0137f, 0.0071f, 0.0033f), PivotType.ObjectCenter);
            }
            gizmo.Stop(_commands);

            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(Positions(), Is.Not.EqualTo(committed), "The native undo is expected to leave rounding errors.");
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(Positions(), Is.EqualTo(original));
            Assert.That(_commands.CanUndo(), Is.False);

            Vector3[] Positions() => _mesh.Geometry.VertexArray.Select(vertex => vertex.Position3()).ToArray();
        }

        [Test]
        public void DeleteIsUnavailableWithoutAnObjectOrFaceSelection()
        {
            var delete = Get<EditorDeleteService>();
            Assert.That(delete.CanDelete, Is.False);

            Select(GeometrySelectionMode.Object);
            Assert.That(delete.CanDelete, Is.True);

            Select(GeometrySelectionMode.Vertex);
            Assert.That(delete.CanDelete, Is.False);

            Select(GeometrySelectionMode.Edge);
            Assert.That(delete.CanDelete, Is.False);

            _selection.SetState(new FaceSelectionState { RenderObject = _mesh });
            Assert.That(delete.CanDelete, Is.False);
        }

        [Test]
        public void DeleteRemovesTheSelectedObjectAndUndoRestoresIt()
        {
            var delete = Get<EditorDeleteService>();
            var parent = _mesh.Parent;
            Select(GeometrySelectionMode.Object);
            Assert.That(delete.CanDelete, Is.True);

            delete.Delete();

            Assert.That(parent.Children, Does.Not.Contain(_mesh));
            Assert.That(delete.CanDelete, Is.False);
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(parent.Children, Does.Contain(_mesh));
            Assert.That(delete.CanDelete, Is.True);
        }

        [Test]
        public void DeleteRemovesOnlyTheSelectedFaceAndUndoRestoresIt()
        {
            _graphics.Setup(context => context.Clone()).Returns(_graphics.Object);
            var delete = Get<EditorDeleteService>();
            var indices = _mesh.Geometry.IndexArray.ToArray();
            Select(GeometrySelectionMode.Face);
            Assert.That(delete.CanDelete, Is.True);

            delete.Delete();

            Assert.That(_mesh.Geometry.GetIndexCount(), Is.EqualTo(indices.Length - 3));
            Assert.That(delete.CanDelete, Is.False);
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(indices));
            Assert.That(delete.CanDelete, Is.True);
        }

        [Test]
        public void TransformsCanBeUndoneAfterUndoingDeleteFaces()
        {
            _graphics.Setup(context => context.Clone()).Returns(_graphics.Object);
            Select(GeometrySelectionMode.Face);
            var original = _mesh.Geometry.VertexArray.ToArray();
            Commit(KitbashTransformDelta.Identity with { Translation = 2 * Vector3.UnitX });
            var geometry = _mesh.Geometry;

            var delete = new DeleteFaceCommand(_selection);
            delete.Configure(geometry, [0]);
            _commands.ExecuteCommand(delete);
            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_mesh.Geometry, Is.Not.SameAs(geometry));

            Assert.That(_commands.TryUndo(), Is.True);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(original));
            Assert.That(_uploadedVertices, Is.EqualTo(original));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FailedIndexUploadRollsBackAllMeshesAndKeepsBothHistoryStacks(bool undo)
        {
            var otherGpu = new Mock<IGraphicsCardGeometry>();
            VertexPositionNormalTextureCustom[]? otherUploadedVertices = null;
            ushort[]? otherUploadedIndices = null;
            var failNextUpload = false;
            otherGpu.Setup(context => context.RebuildVertexBuffer(It.IsAny<VertexPositionNormalTextureCustom[]>(), It.IsAny<VertexDeclaration>()))
                .Callback<VertexPositionNormalTextureCustom[], VertexDeclaration>((vertices, _) => otherUploadedVertices = vertices.ToArray());
            otherGpu.Setup(context => context.RebuildIndexBuffer(It.IsAny<ushort[]>())).Callback<ushort[]>(indices =>
            {
                otherUploadedIndices = indices.ToArray();
                if (!failNextUpload)
                    return;
                failNextUpload = false;
                throw new InvalidOperationException("Test index upload failure");
            });

            var other = AddMesh(_scene.RootNode, [Vertex(1, 0), Vertex(2, 0), Vertex(1, 1)], [0, 1, 2], otherGpu.Object);
            SelectObjects(_mesh, other);
            var mirror = KitbashTransformDelta.Identity with { Scale = new Vector3(-1, 1, 1) };
            Commit(mirror);
            Commit(mirror);
            Assert.That(_context.TryUndo(), Is.True);
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            var indices = _mesh.Geometry.IndexArray.ToArray();
            var bounds = _mesh.Geometry.BoundingBox;
            var otherVertices = other.Geometry.VertexArray.ToArray();
            var otherIndices = other.Geometry.IndexArray.ToArray();
            var otherBounds = other.Geometry.BoundingBox;

            failNextUpload = true;
            Assert.That(undo ? _context.TryUndo() : _context.TryRedo(), Is.False);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(_mesh.Geometry.IndexArray, Is.EqualTo(indices));
            Assert.That(_mesh.Geometry.BoundingBox, Is.EqualTo(bounds));
            Assert.That(_uploadedVertices, Is.EqualTo(vertices));
            Assert.That(_uploadedIndices, Is.EqualTo(indices));
            Assert.That(other.Geometry.VertexArray, Is.EqualTo(otherVertices));
            Assert.That(other.Geometry.IndexArray, Is.EqualTo(otherIndices));
            Assert.That(other.Geometry.BoundingBox, Is.EqualTo(otherBounds));
            Assert.That(otherUploadedVertices, Is.EqualTo(otherVertices));
            Assert.That(otherUploadedIndices, Is.EqualTo(otherIndices));
            Assert.That(_commands.CanUndo(), Is.True);
            Assert.That(_commands.CanRedo, Is.True);
            Assert.That(undo ? _context.TryUndo() : _context.TryRedo(), Is.True);
            Assert.That(otherUploadedIndices, Is.EqualTo(new ushort[] { 0, 1, 2 }));
        }

        [Test]
        public void NegativeScaleWithoutChangedWindingDoesNotUploadIndices()
        {
            Select(GeometrySelectionMode.Vertex);
            var geometry = _mesh.Geometry;
            var indices = geometry.IndexArray;
            var before = geometry.VertexArray.ToArray();
            _graphics.Invocations.Clear();
            Commit(KitbashTransformDelta.Identity with { Scale = new Vector3(-1, 1, 1) });
            Assert.That(geometry.VertexArray[0].Tangent, Is.EqualTo(Vector3.Left));
            Assert.That(_context.TryUndo(), Is.True);
            Assert.That(geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_context.TryRedo(), Is.True);
            Assert.That(geometry.IndexArray, Is.SameAs(indices));
            _graphics.Verify(gpu => gpu.RebuildIndexBuffer(It.IsAny<ushort[]>()), Times.Never);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ViewportConsumesFailedHistoryShortcutAndReportsTheFailure(bool undo)
        {
            Select(GeometrySelectionMode.Vertex);
            Commit(KitbashTransformDelta.Identity with { Translation = 2 * Vector3.UnitX });
            if (!undo)
                Assert.That(_context.TryUndo(), Is.True);

            var events = Get<IEventHub>();
            var failures = new List<CommandReplayFailedEvent>();
            events.Register<CommandReplayFailedEvent>(this, failures.Add);
            try
            {
                _mesh.Geometry.IndexArray[0] = 2;
                var modifiers = undo ? ViewportModifiers.Control : ViewportModifiers.Control | ViewportModifiers.Shift;
                Assert.That(_host.OnKey(new ViewportKeyTransition(Keys.Z, true, modifiers), Vector2.Zero), Is.True);
                Assert.That(failures, Has.Count.EqualTo(1));
                Assert.That(failures[0].Operation, Is.EqualTo(undo ? "Undo" : "Redo"));
                Assert.That(failures[0].Reason, Does.Contain("no longer matches"));
                Assert.That(undo ? _commands.CanUndo() : _commands.CanRedo, Is.False);
            }
            finally { events.UnRegister(this); }
        }

        [TestCase(ViewportModifiers.Control)]
        [TestCase(ViewportModifiers.Control | ViewportModifiers.Shift)]
        public void HistoryShortcutsDoNothingDuringAGesture(ViewportModifiers modifiers)
        {
            Select(GeometrySelectionMode.Vertex);
            Commit(KitbashTransformDelta.Identity with { Translation = Vector3.UnitX });
            using var session = Begin();
            Assert.That(session.TryReplacePreview(KitbashTransformDelta.Identity with { Translation = Vector3.UnitY }), Is.True);
            var preview = _mesh.Geometry.VertexArray.ToArray();

            // The mocked mouse can't be captured, so the lease is put in place by hand.
            var lease = typeof(KitbashInteractionHost).GetField("_lease", BindingFlags.Instance | BindingFlags.NonPublic)!;
            lease.SetValue(_host, Activator.CreateInstance(lease.FieldType, _host));

            Assert.That(_host.OnKey(new ViewportKeyTransition(Keys.Z, true, modifiers), Vector2.Zero), Is.True);
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(preview));
            Assert.That(session.TryCommit(), Is.True);
            Assert.That(_context.TryUndo(), Is.True);
            Assert.That(_context.TryUndo(), Is.True);
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void SparseTransformHistoryReleasesLargePreviewAndBaselineArrays()
        {
            _mesh = AddGrid(200);
            Select(GeometrySelectionMode.Vertex);
            var snapshots = CommitSparseTransformAndTrackSnapshots();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.That(snapshots.Any(snapshot => snapshot.IsAlive), Is.False);
            Assert.That(_context.TryUndo(), Is.True);
            Assert.That(_context.TryRedo(), Is.True);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private WeakReference[] CommitSparseTransformAndTrackSnapshots()
        {
            using var session = Begin();
            Assert.That(session.TryReplacePreview(KitbashTransformDelta.Identity with { Translation = Vector3.UnitX }), Is.True);
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var targets = (Array)session.GetType().GetField("_targets", fields)!.GetValue(session)!;
            var target = targets.GetValue(0)!;
            var baseline = target.GetType().GetProperty("Baseline")!.GetValue(target)!;
            var previews = (Array)session.GetType().GetField("_preview", fields)!.GetValue(session)!;
            var preview = previews.GetValue(0)!;
            var vertices = baseline.GetType().GetProperty("Vertices")!;
            var indices = baseline.GetType().GetProperty("Indices")!;
            WeakReference[] snapshots = [new(vertices.GetValue(baseline)), new(vertices.GetValue(preview)), new(indices.GetValue(baseline))];
            Assert.That(session.TryCommit(), Is.True);
            return snapshots;
        }

        [TestCase(GeometrySelectionMode.Object)]
        [TestCase(GeometrySelectionMode.Vertex)]
        public void NativeTransformPanelDisablesEdgeModeAndRecoversWhenSwitchingBack(GeometrySelectionMode mode)
        {
            var panel = Get<TransformToolViewModel>();
            Select(mode);
            Assert.That(panel.ButtonEnabled, Is.True);
            Assert.That(panel.ShowVertexFalloff.Value, Is.EqualTo(mode == GeometrySelectionMode.Vertex));
            Select(GeometrySelectionMode.Edge);
            Assert.That(panel.ButtonEnabled, Is.False);
            Assert.That(panel.ShowVertexFalloff.Value, Is.False);
            Select(mode);
            Assert.That(panel.ButtonEnabled, Is.True);
            Assert.That(panel.ShowVertexFalloff.Value, Is.EqualTo(mode == GeometrySelectionMode.Vertex));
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

        [Test]
        public void XRayEdgePickingAndPublicPoseReuseTheCacheAndDetectInPlaceEdits()
        {
            _mesh.Parent.RemoveObject(_mesh);
            _mesh = AddMesh(_scene.RootNode,
                [Vertex(-0.5f, -0.5f, 0.6f), Vertex(0.5f, -0.5f, 0.6f), Vertex(-0.5f, 0.5f, 0.6f), Vertex(0.5f, 0.5f, 0.6f)],
                [0, 2, 1, 1, 2, 3]);
            var other = AddMesh(_scene.RootNode,
                [Vertex(-0.5f, -0.5f, 0.2f), Vertex(0.5f, -0.5f, 0.2f), Vertex(-0.5f, 0.5f, 0.2f)], [0, 2, 1]);
            Select(GeometrySelectionMode.Edge);
            SetIdentityCamera();
            var builds = _host.EdgeTopologyBuildCount;
            var query = new KitbashSelectionQuery(KitbashSelectionShape.Box, Vector2.Zero, new Vector2(400, 300));

            Assert.That(_context.TryPickSelection(query, out _), Is.True);
            Assert.That(_host.EdgeTopologyBuildCount, Is.EqualTo(builds));
            Assert.That(_context.TryPickSelection(query with { XRay = true }, out var through), Is.True);
            Assert.That(_host.EdgeTopologyBuildCount, Is.EqualTo(builds + 1));
            Assert.That(_context.TryGetMeshPose(out var pose), Is.True);
            Assert.That(pose.WorldVertices, Has.Count.EqualTo(4));
            Assert.That(pose.Edges, Is.EqualTo(through.Edges));
            Assert.That(_host.EdgeTopologyBuildCount, Is.EqualTo(builds + 1));

            Assert.That(_context.TryGetMeshPose(other, out _), Is.True);
            Assert.That(_context.TryGetMeshPose(out var cachedPose), Is.True);
            Assert.That(cachedPose.Edges, Is.SameAs(pose.Edges));
            Assert.That(_host.EdgeTopologyBuildCount, Is.EqualTo(builds + 2));

            _mesh.Geometry.IndexArray[5] = 0;
            Assert.That(_context.TryGetMeshPose(out var updated), Is.True);
            Assert.That(_host.EdgeTopologyBuildCount, Is.EqualTo(builds + 3));
            Assert.That(updated.Edges, Has.Count.EqualTo(3));
            Assert.That(updated.Indices[5], Is.Zero);
            Assert.That(pose.Edges, Has.Count.EqualTo(5));
            Assert.That(pose.Indices[5], Is.EqualTo(3));
        }

        [TestCase(128)]
        [TestCase(200)]
        [Category("Performance")]
        public void HighPolygonVertexBoxPickingBenchmark(int gridSize)
        {
            _mesh.Parent.RemoveObject(_mesh);
            _mesh = AddGrid(gridSize);
            const float occluderHalfWidth = 0.137f;
            AddMesh(_scene.RootNode,
                [Vertex(-occluderHalfWidth, -0.9f, 0.2f), Vertex(occluderHalfWidth, -0.9f, 0.2f),
                 Vertex(-occluderHalfWidth, 0.9f, 0.2f), Vertex(occluderHalfWidth, 0.9f, 0.2f)],
                [0, 2, 1, 1, 2, 3]);
            Select(GeometrySelectionMode.Vertex);
            SetIdentityCamera();

            var query = new KitbashSelectionQuery(KitbashSelectionShape.Box, new Vector2(20, 15), new Vector2(380, 285));
            var allIndices = Enumerable.Range(0, _mesh.Geometry.VertexCount()).ToArray();
            var visibleIndices = allIndices.Where(i => MathF.Abs(_mesh.Geometry.VertexArray[i].Position.X) > occluderHalfWidth).ToArray();
            Assert.That(visibleIndices.Length, Is.LessThan(allIndices.Length));

            foreach (var xRay in new[] { false, true })
            {
                const int warmups = 5;
                const int iterations = 40;
                var box = query with { XRay = xRay };
                var edgeBuilds = _host.EdgeTopologyBuildCount;
                for (var i = 0; i < warmups; i++)
                    Assert.That(_context.TryPickSelection(box, out _), Is.True);

                var samples = new double[iterations];
                long allocatedBytes = 0;
                for (var i = 0; i < iterations; i++)
                {
                    var startBytes = GC.GetAllocatedBytesForCurrentThread();
                    var startTime = Stopwatch.GetTimestamp();
                    var hit = _context.TryPickSelection(box, out var result);
                    samples[i] = Stopwatch.GetElapsedTime(startTime).TotalMilliseconds;
                    allocatedBytes += GC.GetAllocatedBytesForCurrentThread() - startBytes;
                    Assert.That(hit, Is.True);
                    Assert.That(result.Indices?.Count, Is.EqualTo(xRay ? allIndices.Length : visibleIndices.Length));
                }

                Assert.That(_context.TryPickSelection(box, out var verified), Is.True);
                Assert.That(verified.Indices, Is.EquivalentTo(xRay ? allIndices : visibleIndices));
                Array.Sort(samples);
                var builds = _host.EdgeTopologyBuildCount - edgeBuilds;
                var p50 = samples[(int)Math.Ceiling(iterations * 0.50) - 1];
                var p95 = samples[(int)Math.Ceiling(iterations * 0.95) - 1];
                TestContext.Progress.WriteLine(FormattableString.Invariant(
                    $"Vertex box | {2 * gridSize * gridSize} target triangles + 2 occluder triangles | XRay={xRay} | p50={p50:F3} ms | p95={p95:F3} ms | {allocatedBytes / iterations} B/query | edge topology builds={builds} | n={iterations}"));
                Assert.That(builds, Is.Zero);
            }
        }

        private void SetIdentityCamera()
        {
            var camera = Get<ArcBallCamera>();
            camera.ViewMatrixOverride = Matrix.Identity;
            camera.ProjectionMatrixOverride = Matrix.Identity;
        }

        private Rmv2MeshNode AddGrid(int cells)
        {
            var rowSize = cells + 1;
            var vertices = new VertexPositionNormalTextureCustom[rowSize * rowSize];
            var indices = new ushort[cells * cells * 6];
            for (var y = 0; y <= cells; y++)
                for (var x = 0; x <= cells; x++)
                    vertices[y * rowSize + x] = Vertex(-0.8f + 1.6f * x / cells, -0.8f + 1.6f * y / cells, 0.6f);

            var offset = 0;
            for (var y = 0; y < cells; y++)
            {
                for (var x = 0; x < cells; x++)
                {
                    var first = (ushort)(y * rowSize + x);
                    var right = (ushort)(first + 1);
                    var up = (ushort)(first + rowSize);
                    indices[offset++] = first;
                    indices[offset++] = up;
                    indices[offset++] = right;
                    indices[offset++] = right;
                    indices[offset++] = up;
                    indices[offset++] = (ushort)(up + 1);
                }
            }
            return AddMesh(_scene.RootNode, vertices, indices);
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

        private void Commit(KitbashTransformDelta delta)
        {
            using var session = Begin();
            Assert.That(session.TryReplacePreview(delta), Is.True);
            Assert.That(session.TryCommit(), Is.True);
        }

        private void SelectObjects(params Rmv2MeshNode[] meshes)
        {
            var state = new ObjectSelectionState();
            state.ModifySelection(meshes, onlyRemove: false);
            _selection.SetState(state);
        }

        private Rmv2MeshNode AddMesh(ISceneNode parent, VertexPositionNormalTextureCustom[] vertices, ushort[] indices,
            IGraphicsCardGeometry? graphics = null) =>
            parent.AddObject(new Rmv2MeshNode(new MeshObject(graphics ?? _graphics.Object, "") { VertexArray = vertices, IndexArray = indices },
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
