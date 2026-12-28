using Editors.KitbasherEditor;
using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Interactions;
using Editors.KitbasherEditor.UvEditor.Operations;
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
    /// <summary>Moving UV points from the UV editor: live preview, one undo step per move, and agreement with the main undo stack.</summary>
    [Apartment(ApartmentState.STA)]
    public sealed class UvEditorMoveTests
    {
        private AssetEditorTestRunner _runner = null!;
        private SelectionManager _selection = null!;
        private SceneManager _scene = null!;
        private CommandManager _commands = null!;
        private KitbashToolLock _lock = null!;
        private Rmv2MeshNode _mesh = null!;
        private UvEditorViewModel _viewModel = null!;
        private VertexPositionNormalTextureCustom[] _uploaded = null!;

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
            graphics.Setup(context => context.RebuildVertexBuffer(It.IsAny<VertexPositionNormalTextureCustom[]>(), It.IsAny<VertexDeclaration>()))
                .Callback<VertexPositionNormalTextureCustom[], VertexDeclaration>((vertices, _) => _uploaded = vertices.ToArray());

            // Triangle 0,1,2 and triangle 3,4,5. Vertex 3 sits at the position of vertex 1 but has another UV, so the corner is a seam.
            _mesh = _scene.RootNode.AddObject(new Rmv2MeshNode(new MeshObject(graphics.Object, "")
            {
                VertexArray = [Vertex(0, 0, 0, 0), Vertex(1, 0, 1, 0), Vertex(0, 1, 0, 1), Vertex(1, 0, 5, 0), Vertex(2, 0, 6, 0), Vertex(1, 1, 5, 1)],
                IndexArray = [0, 1, 2, 3, 4, 5],
            }, new WeightedMaterial(), null!, null!));
            _uploaded = _mesh.Geometry.VertexArray.ToArray();

            _viewModel = new UvEditorViewModel(_lock, _selection, Get<IEventHub>(), Get<IPackFileService>(), Get<LocalizationManager>(), _commands, Get<IKitbashMeshEditService>());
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
        public void BeginMove_WithoutSelection_Fails()
        {
            Assert.That(_viewModel.BeginMove(), Is.False);
            Assert.That(_viewModel.IsMoving, Is.False);
        }

        [Test]
        public void Preview_ShowsTheMoveInTheMeshAndTheGpuBufferWithoutAnUndoStep()
        {
            var before = _mesh.Geometry.VertexArray[3].TextureCoordinate;
            SelectPhysical(3);

            Assert.That(_viewModel.BeginMove(), Is.True);
            _viewModel.UpdateMove(new Vector2(0.5f, 0.25f));

            Assert.That(_mesh.Geometry.VertexArray[3].TextureCoordinate, Is.EqualTo(before + new Vector2(0.5f, 0.25f)));
            Assert.That(_uploaded[3].TextureCoordinate, Is.EqualTo(before + new Vector2(0.5f, 0.25f)));
            Assert.That(_commands.CanUndo(), Is.False);
            Assert.That(_viewModel.IsMoving, Is.True);
        }

        [Test]
        public void Preview_FollowsTheLatestOffsetInsteadOfAddingUp()
        {
            var before = _mesh.Geometry.VertexArray[3].TextureCoordinate;
            SelectPhysical(3);
            _viewModel.BeginMove();

            _viewModel.UpdateMove(new Vector2(1, 1));
            _viewModel.UpdateMove(new Vector2(0.25f, 0));

            Assert.That(_mesh.Geometry.VertexArray[3].TextureCoordinate, Is.EqualTo(before + new Vector2(0.25f, 0)));
        }

        [Test]
        public void CancelMove_RestoresTheMeshAndLeavesNoUndoStep()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(3);
            _viewModel.BeginMove();
            _viewModel.UpdateMove(new Vector2(0.5f, 0.25f));

            _viewModel.CancelMove();

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
            Assert.That(_uploaded, Is.EqualTo(vertices));
            Assert.That(_commands.CanUndo(), Is.False);
            Assert.That(_viewModel.IsMoving, Is.False);
            Assert.That(_viewModel.MoveTransform.IsIdentity, Is.True);
        }

        [Test]
        public void Dispose_DuringAMove_RestoresTheMesh()
        {
            var vertices = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(3);
            _viewModel.BeginMove();
            _viewModel.UpdateMove(new Vector2(0.5f, 0.25f));

            _viewModel.Dispose();

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(vertices));
        }

        [Test]
        public void CommitMove_IsOneUndoStepAndKeepsTheSelection()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(3);
            _viewModel.BeginMove();
            _viewModel.UpdateMove(new Vector2(0.1f, 0));
            _viewModel.UpdateMove(new Vector2(0.3f, 0));
            _viewModel.UpdateMove(new Vector2(0.5f, 0.25f));

            Assert.That(_viewModel.CommitMove(), Is.True);

            var moved = before[3].TextureCoordinate + new Vector2(0.5f, 0.25f);
            Assert.That(_mesh.Geometry.VertexArray[3].TextureCoordinate, Is.EqualTo(moved));
            var uv0 = _viewModel.Topology!.Channel(UvChannel.Uv0);
            Assert.That(uv0.PositionOfPoint(uv0.PointOfPhysical(3)), Is.EqualTo(moved));
            Assert.That(_viewModel.Selection!.Points(), Is.EqualTo(new[] { uv0.PointOfPhysical(3) }), "only the moved point stays selected, not the other side of the seam");
            Assert.That(_viewModel.IsMoving, Is.False);
            Assert.That(_viewModel.CanUndo, Is.True);

            _viewModel.Undo();

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_commands.CanUndo(), Is.False, "one move is one undo step");
            Assert.That(_viewModel.CanRedo, Is.True);
        }

        [Test]
        public void CommitMove_OnlyMovesTheSelectedPointAndTheChosenChannel()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(3);
            _viewModel.BeginMove();
            _viewModel.UpdateMove(new Vector2(0.5f, 0.25f));
            _viewModel.CommitMove();

            var after = _mesh.Geometry.VertexArray;
            for (var i = 0; i < after.Length; i++)
            {
                Assert.That(after[i].TextureCoordinate1, Is.EqualTo(before[i].TextureCoordinate1), $"UV1 of {i}");
                Assert.That(after[i].Position, Is.EqualTo(before[i].Position), $"position of {i}");
                if (i != 3)
                    Assert.That(after[i].TextureCoordinate, Is.EqualTo(before[i].TextureCoordinate), $"UV0 of {i}");
            }
        }

        [Test]
        public void CommitMove_InUv1_LeavesUv0Alone()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            _viewModel.SelectedChannel = UvChannel.Uv1;
            SelectPhysical(2);
            _viewModel.BeginMove();
            _viewModel.UpdateMove(new Vector2(0.5f, 0.25f));
            _viewModel.CommitMove();

            var after = _mesh.Geometry.VertexArray;
            Assert.That(after[2].TextureCoordinate1, Is.EqualTo(before[2].TextureCoordinate1 + new Vector2(0.5f, 0.25f)));
            for (var i = 0; i < after.Length; i++)
                Assert.That(after[i].TextureCoordinate, Is.EqualTo(before[i].TextureCoordinate), $"UV0 of {i}");
        }

        [Test]
        public void MoveWithoutAChange_LeavesNoUndoStep()
        {
            SelectPhysical(3);
            _viewModel.BeginMove();
            _viewModel.UpdateMove(Vector2.Zero);

            Assert.That(_viewModel.CommitMove(), Is.False);

            Assert.That(_commands.CanUndo(), Is.False);
            Assert.That(_viewModel.IsMoving, Is.False);
        }

        [Test]
        public void UndoAndRedoFromTheMainHistory_RefreshTheUvEditor()
        {
            var before = _mesh.Geometry.VertexArray[3].TextureCoordinate;
            SelectPhysical(3);
            _viewModel.BeginMove();
            _viewModel.UpdateMove(new Vector2(0.5f, 0));
            _viewModel.CommitMove();
            var changes = 0;
            _viewModel.GeometryChanged += () => changes++;

            Assert.That(_commands.TryUndo(), Is.True);

            var uv0 = _viewModel.Topology!.Channel(UvChannel.Uv0);
            Assert.That(uv0.PositionOfPoint(uv0.PointOfPhysical(3)), Is.EqualTo(before));
            Assert.That(_viewModel.Selection!.Points(), Is.EqualTo(new[] { uv0.PointOfPhysical(3) }));
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(_viewModel.CanRedo, Is.True);

            Assert.That(_commands.TryRedo(), Is.True);

            uv0 = _viewModel.Topology.Channel(UvChannel.Uv0);
            Assert.That(uv0.PositionOfPoint(uv0.PointOfPhysical(3)), Is.EqualTo(before + new Vector2(0.5f, 0)));
            Assert.That(changes, Is.EqualTo(2));
        }

        [Test]
        public void NumericEntry_MovesTheCentreOfTheSelectionAsOneUndoStep()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(0, 1);
            Assert.That(_viewModel.CenterU, Is.EqualTo(0.5).Within(1e-6));
            Assert.That(_viewModel.CenterV, Is.EqualTo(0).Within(1e-6));

            _viewModel.CenterU = 2.5;

            Assert.That(_mesh.Geometry.VertexArray[0].TextureCoordinate, Is.EqualTo(before[0].TextureCoordinate + new Vector2(2, 0)));
            Assert.That(_mesh.Geometry.VertexArray[1].TextureCoordinate, Is.EqualTo(before[1].TextureCoordinate + new Vector2(2, 0)));
            Assert.That(_viewModel.CenterU, Is.EqualTo(2.5).Within(1e-6));
            Assert.That(_viewModel.IsMoving, Is.False);

            _viewModel.CenterV = -1;
            Assert.That(_mesh.Geometry.VertexArray[0].TextureCoordinate.Y, Is.EqualTo(-1).Within(1e-6));

            _viewModel.Undo();
            _viewModel.Undo();
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void NumericEntry_ThatIsNotANumber_ChangesNothing()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(0, 1);

            _viewModel.CenterU = double.NaN;

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_viewModel.ErrorText, Is.Not.Empty);
            Assert.That(_viewModel.CenterU, Is.EqualTo(0.5).Within(1e-6));
        }

        [Test]
        public void ScaleOfTheSelection_IsPreviewedAndIsOneUndoStep()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(0, 1);
            _viewModel.BeginMove();

            _viewModel.UpdateTransform(UvAffine.ScaleAbout(new Vector2(0, 0), 5, 1));
            _viewModel.UpdateTransform(UvAffine.ScaleAbout(new Vector2(0, 0), 2, 1));

            Assert.That(_mesh.Geometry.VertexArray[1].TextureCoordinate, Is.EqualTo(new Vector2(2, 0)), "the last transform replaces the earlier one");
            Assert.That(_uploaded[1].TextureCoordinate, Is.EqualTo(new Vector2(2, 0)));
            Assert.That(_viewModel.CenterU, Is.EqualTo(1).Within(1e-6));
            Assert.That(_commands.CanUndo(), Is.False);

            Assert.That(_viewModel.CommitMove(), Is.True);

            Assert.That(_mesh.Geometry.VertexArray[0].TextureCoordinate, Is.EqualTo(new Vector2(0, 0)));
            Assert.That(_mesh.Geometry.VertexArray[2].TextureCoordinate, Is.EqualTo(before[2].TextureCoordinate), "unselected points stay");
            Assert.That(_viewModel.Selection!.Count, Is.EqualTo(2));
            _viewModel.Undo();
            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void RotationOfTheSelection_ChangesOnlyTheChosenChannel()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(0, 1);
            _viewModel.BeginMove();

            _viewModel.UpdateTransform(UvAffine.RotateAbout(new Vector2(0.5f, 0), MathF.PI));
            _viewModel.CommitMove();

            var after = _mesh.Geometry.VertexArray;
            Assert.That(Vector2.Distance(after[0].TextureCoordinate, new Vector2(1, 0)), Is.LessThan(1e-5f));
            Assert.That(Vector2.Distance(after[1].TextureCoordinate, new Vector2(0, 0)), Is.LessThan(1e-5f));
            for (var i = 0; i < after.Length; i++)
                Assert.That(after[i].TextureCoordinate1, Is.EqualTo(before[i].TextureCoordinate1));
        }

        [Test]
        public void CancelledScale_RestoresTheMesh()
        {
            var before = _mesh.Geometry.VertexArray.ToArray();
            SelectPhysical(0, 1);
            _viewModel.BeginMove();
            _viewModel.UpdateTransform(UvAffine.ScaleAbout(Vector2.Zero, 3, 3));

            _viewModel.CancelMove();

            Assert.That(_mesh.Geometry.VertexArray, Is.EqualTo(before));
            Assert.That(_viewModel.MoveTransform.IsIdentity, Is.True);
            Assert.That(_commands.CanUndo(), Is.False);
        }

        [Test]
        public void SelectionAndHistoryButtons_FollowTheMove()
        {
            Assert.That(_viewModel.CanUndo, Is.False);
            Assert.That(_viewModel.HasSelection, Is.False);

            SelectPhysical(3);
            Assert.That(_viewModel.HasSelection, Is.True);

            _viewModel.BeginMove();
            Assert.That(_viewModel.CanUndo, Is.False, "no history changes while a drag is open");
        }

        [Test]
        public void MeshRemovedWhileOpen_RequestsCloseAndDisposeIsSafe()
        {
            var closeRequests = 0;
            _viewModel.CloseRequested += () => closeRequests++;

            _mesh.Parent!.RemoveObject(_mesh);

            Assert.That(closeRequests, Is.EqualTo(1));
            Assert.That(_lock.IsLocked, Is.False);
            Assert.That(() => _viewModel.Dispose(), Throws.Nothing);
        }

        [Test]
        public void MeshRemovedDuringADrag_DisposeDoesNotThrow()
        {
            SelectPhysical(3);
            _viewModel.BeginMove();
            _viewModel.UpdateMove(new Vector2(0.5f, 0));

            _mesh.Parent!.RemoveObject(_mesh);

            Assert.That(() => _viewModel.Dispose(), Throws.Nothing);
            Assert.That(_commands.CanUndo(), Is.False, "the abandoned drag leaves no undo step");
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
