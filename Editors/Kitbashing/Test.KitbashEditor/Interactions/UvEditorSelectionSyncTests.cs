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
    /// <summary>The UV editor and the 3D vertex selection follow each other, without echoing back.</summary>
    [Apartment(ApartmentState.STA)]
    public sealed class UvEditorSelectionSyncTests
    {
        private AssetEditorTestRunner _runner = null!;
        private SelectionManager _selection = null!;
        private SceneManager _scene = null!;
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
            _lock = Get<KitbashToolLock>();

            // Triangle 0,1,2 and triangle 3,4,5. Vertex 3 sits at the position of vertex 1 but has another UV, and the triangles share the edge from there to
            // (0,1), so the corner is a seam. Vertex 5 is at the position of vertex 2 with another normal, so it is a hard edge and stays a vertex of its own.
            var vertices = new[] { Vertex(0, 0, 0, 0), Vertex(1, 0, 1, 0), Vertex(0, 1, 0, 1), Vertex(1, 0, 5, 0), Vertex(2, 0, 6, 0), Vertex(0, 1, 5, 1) };
            vertices[5].Normal = -Vector3.UnitZ;
            _mesh = _scene.RootNode.AddObject(new Rmv2MeshNode(new MeshObject(Mock.Of<IGraphicsCardGeometry>(), "")
            {
                VertexArray = vertices,
                IndexArray = [0, 1, 2, 3, 4, 5],
            }, new WeightedMaterial(), null!, null!));

            _viewModel = new UvEditorViewModel(_lock, _selection, Get<IEventHub>(), Get<IPackFileService>(), Get<LocalizationManager>(), Get<CommandManager>());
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
        public void SceneSelection_SelectsAllUvPointsOfTheLogicalVertex()
        {
            var changes = 0;
            _viewModel.SelectionChanged += () => changes++;

            SceneState().ModifySelection([1], onlyRemove: false);

            var uv0 = _viewModel.Topology!.Channel(UvChannel.Uv0);
            Assert.That(_viewModel.Selection!.Points(), Is.EqualTo(new[] { uv0.PointOfPhysical(1), uv0.PointOfPhysical(3) }.Order()));
            Assert.That(_viewModel.SelectedPointCount, Is.EqualTo(2));
            Assert.That(changes, Is.EqualTo(1));
        }

        [Test]
        public void CanvasSelection_SelectsEveryVertexOfTheLogicalVertexInTheScene_WithoutEchoing()
        {
            var uv0 = _viewModel.Topology!.Channel(UvChannel.Uv0);
            var changes = 0;
            _viewModel.SelectionChanged += () => changes++;

            _viewModel.ApplyCanvasSelection([uv0.PointOfPhysical(1)], UvSelectMode.Replace);

            Assert.That(SceneState().SelectedVertices, Is.EqualTo(new[] { 1, 3 }));
            Assert.That(_viewModel.Selection!.Points(), Is.EqualTo(new[] { uv0.PointOfPhysical(1) }));
            Assert.That(_viewModel.SelectedPointCount, Is.EqualTo(1));
            Assert.That(changes, Is.EqualTo(1));
        }

        [Test]
        public void CanvasSelection_ClearingTheSelectionClearsTheScene()
        {
            _viewModel.ApplyCanvasSelection([0, 1], UvSelectMode.Replace);

            _viewModel.ApplyCanvasSelection([], UvSelectMode.Replace);

            Assert.That(SceneState().SelectedVertices, Is.Empty);
        }

        [Test]
        public void SwitchingChannel_KeepsTheSameCornersSelected()
        {
            SceneState().ModifySelection([2], onlyRemove: false);

            _viewModel.SelectedChannel = UvChannel.Uv1;

            var uv1 = _viewModel.Topology!.Channel(UvChannel.Uv1);
            Assert.That(_viewModel.Selection!.Channel, Is.EqualTo(UvChannel.Uv1));
            Assert.That(_viewModel.Selection.Points(), Is.EqualTo(new[] { uv1.PointOfPhysical(2) }));
            Assert.That(SceneState().SelectedVertices, Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void AfterDispose_SceneSelectionIsNoLongerFollowed()
        {
            var state = SceneState();
            _viewModel.Dispose();

            state.ModifySelection([0], onlyRemove: false);

            Assert.That(_viewModel.Selection!.Count, Is.Zero);
        }

        private VertexSelectionState SceneState() => _selection.GetState<VertexSelectionState>()!;

        private T Get<T>() where T : notnull => _runner.GetRequiredServiceInCurrentEditorScope<T>();

        private static VertexPositionNormalTextureCustom Vertex(float x, float y, float u, float v) => new()
        {
            Position = new Vector4(x, y, 0, 1), Normal = Vector3.UnitZ, Tangent = Vector3.UnitX, BiNormal = Vector3.UnitY,
            TextureCoordinate = new Vector2(u, v), TextureCoordinate1 = new Vector2(u, v),
        };
    }
}
