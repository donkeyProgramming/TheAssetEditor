using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Editors.BmdEditor;
using Editors.BmdEditor.Services;
using Editors.BmdEditor.ViewModels;
using Editors.KitbasherEditor;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Gizmo;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.WpfWindow;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Moq;
using Shared.Core.Commands;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.ToolCreation;
using Shared.GameFormats.Bmd;
using Shared.GameFormats.RigidModel.MaterialHeaders;
using Test.TestingUtility.Shared;
using CommandManager = Shared.Core.Events.CommandManager;
using Keyboard = System.Windows.Input.Keyboard;
using MouseButton = GameWorld.Core.Components.Input.MouseButton;

namespace E2EVerification
{
    [Apartment(ApartmentState.STA)]
    public sealed class ViewportInputEditorTests
    {
        private static readonly GameTime s_frame = new();
        private AssetEditorTestRunner? _runner;
        private GraphicsDevice? _device;
        private Viewport _oldViewport;
        private Border _viewport = null!;

        [SetUp]
        public void SetUp()
        {
            _viewport = new Border();
            _viewport.Measure(new Size(400, 300));
            _viewport.Arrange(new Rect(0, 0, 400, 300));
            var game = new Mock<IWpfGame>();
            game.Setup(value => value.GetFocusElement()).Returns(_viewport);
            _runner = new AssetEditorTestRunner([new KitbasherPlugin(), new BmdEditorPlugin()], configureServices: services =>
            {
                services.RemoveAll<IMouseComponent>();
                services.AddScoped<IMouseComponent>(sp => new MouseComponent(game.Object, sp.GetRequiredService<IScopedLogger>()));
            });
            _runner.CreateCaContainer();
            _device = _runner.ServiceProvider.GetRequiredService<IWpfGame>().GraphicsDevice;
            _oldViewport = _device.Viewport;
            _device.Viewport = new Viewport(0, 0, 400, 300);
        }

        [TearDown]
        public void TearDown()
        {
            if (_device != null)
                _device.Viewport = _oldViewport;
            _runner?.Dispose();
        }

        [Test]
        public void HoldingAltBeforeViewportFocusOrbitsInsteadOfStartingSelection()
        {
            var editor = OpenKitbash();
            var mouse = (MouseComponent)Get<IMouseComponent>(editor);
            var controller = Get<CameraController>(editor);
            var selection = Get<SelectionComponent>(editor);
            var camera = Get<ArcBallCamera>(editor);
            var yaw = camera.Yaw;
            var game = new Mock<IWpfGame>();
            game.Setup(value => value.GetFocusElement()).Returns(_viewport);
            using var keyboard = new WpfKeyboard(game.Object, key => key == Key.LeftAlt);
            Mock.Get(Get<IKeyboardComponent>(editor)).Setup(value => value.IsKeyDown(Keys.LeftAlt))
                .Returns(() => keyboard.GetState().IsKeyDown(Keys.LeftAlt));

            var start = new Vector2(150, 140);
            Sample(mouse, start, false);
            _viewport.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, new Border(), _viewport)
                { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
            var press = new ViewportButtonTransition(MouseButton.Left, true, start, ViewportModifiers.Alt);
            Sample(mouse, start, true, edges: [press]);
            controller.Update(s_frame);
            selection.Update(s_frame);
            Sample(mouse, start + new Vector2(24, 20), true);
            controller.Update(s_frame);
            selection.Update(s_frame);

            Assert.Multiple(() =>
            {
                Assert.That(mouse.MouseOwner, Is.SameAs(controller));
                Assert.That(camera.Yaw, Is.Not.EqualTo(yaw));
                Assert.That(Get<CommandManager>(editor).CanUndo(), Is.False);
                Assert.That(keyboard.DrainTransitions(), Is.Empty);
            });
        }

        [TestCase(ViewportModifiers.Shift)]
        [TestCase(ViewportModifiers.Control)]
        public void SelectionUsesTheReleasePositionAndModifiersAfterTheKeysAreUp(ViewportModifiers modifiers)
        {
            var editor = OpenKitbash();
            var camera = PrepareCamera(editor);
            var scene = Get<SceneManager>(editor);
            var first = scene.RootNode.AddObject(CreateTriangle("first", new Vector3(-2, 0, 0)));
            var second = scene.RootNode.AddObject(CreateTriangle("second", new Vector3(2, 0, 0)));
            var state = Get<SelectionManager>(editor).GetState<ObjectSelectionState>();
            var removing = modifiers == ViewportModifiers.Control;
            state.ModifySelection(removing ? [first, second] : [first], onlyRemove: false);

            var mouse = (MouseComponent)Get<IMouseComponent>(editor);
            var selection = Get<SelectionComponent>(editor);
            var point = Project(camera, second.Position);
            var press = new ViewportButtonTransition(MouseButton.Left, true, point, modifiers);
            Sample(mouse, Project(camera, first.Position), false, edges: [press, press with { IsPressed = false }]);
            selection.Update(s_frame);

            Assert.That(state.CurrentSelection(), Is.EquivalentTo(removing ? new[] { first } : [first, second]));
        }

        [Test]
        public void InterruptedKitbashGizmoCommitsOneUndoStepAndCanDragAgain()
        {
            var editor = OpenKitbash();
            var camera = PrepareCamera(editor);
            var scene = Get<SceneManager>(editor);
            var node = scene.RootNode.AddObject(CreateTriangle("drag mesh", Vector3.Zero));
            var state = Get<SelectionManager>(editor).GetState<ObjectSelectionState>();
            state.ModifySelection([node], onlyRemove: false);
            var gizmo = Get<GizmoComponent>(editor);
            gizmo.SetGizmoMode(GizmoMode.Translate);
            var commands = Get<CommandManager>(editor);
            var stops = 0;
            Get<IEventHub>(editor).Register<CommandStackChangedEvent>(this, command =>
            {
                if (command.IsMutation)
                    stops++;
            });

            var before = node.Geometry.GetVertexById(0);
            var mouse = (MouseComponent)Get<IMouseComponent>(editor);
            var start = Project(camera, node.Geometry.MeshCenter + Vector3.UnitX * 1.2f);
            var press = BeginDrag(mouse, gizmo, start);
            Assert.That(commands.CanUndo(), Is.False);
            var moved = node.Geometry.GetVertexById(0);
            Assert.That(moved, Is.Not.EqualTo(before));

            gizmo.Disable();
            InterruptDrag(mouse, gizmo, start);
            Assert.That(stops, Is.EqualTo(1));
            Assert.That(node.Geometry.GetVertexById(0), Is.EqualTo(moved));
            commands.Undo();
            Assert.Multiple(() =>
            {
                Assert.That(Vector3.Distance(node.Geometry.GetVertexById(0), before), Is.LessThan(0.0001f));
                Assert.That(commands.CanUndo(), Is.False);
            });

            gizmo.SetGizmoMode(GizmoMode.Translate);
            EndInterruptedHoldAndPressAgain(mouse, gizmo, start, press);
            Assert.That(mouse.MouseOwner, Is.SameAs(gizmo));
            Sample(mouse, start, false, generation: 1, edges: [press with { IsPressed = false }]);
            gizmo.Update(s_frame);
            Assert.That(stops, Is.EqualTo(2));
        }

        [Test]
        public void ReleasingKitbashGizmoAfterClearingSelectionReleasesMouseOwnership()
        {
            var editor = OpenKitbash();
            var camera = PrepareCamera(editor);
            var scene = Get<SceneManager>(editor);
            var node = scene.RootNode.AddObject(CreateTriangle("drag mesh", Vector3.Zero));
            var state = Get<SelectionManager>(editor).GetState<ObjectSelectionState>();
            state.ModifySelection([node], onlyRemove: false);
            var gizmo = Get<GizmoComponent>(editor);
            gizmo.SetGizmoMode(GizmoMode.Translate);
            var mouse = (MouseComponent)Get<IMouseComponent>(editor);
            var start = Project(camera, node.Geometry.MeshCenter + Vector3.UnitX * 1.2f);
            var press = BeginDrag(mouse, gizmo, start);

            state.Clear();
            Assert.That(mouse.MouseOwner, Is.SameAs(gizmo));

            var release = press with { IsPressed = false, LogicalPosition = mouse.Position() };
            Sample(mouse, release.LogicalPosition, false, edges: [release]);
            Assert.DoesNotThrow(() => gizmo.Update(s_frame));
            Assert.That(mouse.MouseOwner, Is.Null);
        }

        [Test]
        public void InterruptedBmdGizmoEndsTheGestureOnceAndUndoRestoresTheLight()
        {
            var prefab = BmdElementFactory.CreateEmptyPrefab();
            prefab.PointLights.Add(BmdElementFactory.CreatePointLight());
            var file = PackFile.CreateFromBytes("viewport_drag.bmd", BmdWriter.Write(prefab));
            var pack = _runner!.CreateOutputPack();
            _runner.PackFileService.AddFilesToPack(pack, [new NewPackFileEntry("prefabs", file)]);
            var editor = _runner.CommandFactory.Create<OpenEditorCommand>().Execute<BmdEditorViewModel>(
                _runner.PackFileService.FindFile(@"prefabs\viewport_drag.bmd")!, BmdEditorPlugin.BmdEditor);
            var camera = PrepareCamera(editor);
            editor.SelectComponent(editor.PointLights.Single());
            var gizmo = Get<BmdGizmoComponent>(editor);
            gizmo.SetMode(GizmoMode.Translate);
            var starts = 0;
            var stops = 0;
            gizmo.DragStarted += () => starts++;
            gizmo.DragEnded += () => stops++;

            var mouse = (MouseComponent)Get<IMouseComponent>(editor);
            var start = Project(camera, Vector3.UnitX * 1.2f);
            var press = BeginDrag(mouse, gizmo, start);
            var moved = editor.PointLights.Single().PositionX;
            Assert.That(moved, Is.Not.Zero);
            Assert.That(editor.CanUndo, Is.False);
            gizmo.Disable();
            InterruptDrag(mouse, gizmo, start);
            Assert.Multiple(() =>
            {
                Assert.That(starts, Is.EqualTo(1));
                Assert.That(stops, Is.EqualTo(1));
                Assert.That(editor.PointLights.Single().PositionX, Is.EqualTo(moved));
                Assert.That(editor.CanUndo, Is.True);
            });

            editor.UndoCommand.Execute(null);
            Assert.That(editor.PointLights.Single().PositionX, Is.Zero);
            Assert.That(editor.CanUndo, Is.False);

            gizmo.SetMode(GizmoMode.Translate);
            EndInterruptedHoldAndPressAgain(mouse, gizmo, start, press);
            Assert.That(starts, Is.EqualTo(2));
            Sample(mouse, start, false, generation: 1, edges: [press with { IsPressed = false }]);
            gizmo.Update(s_frame);
            Assert.That(stops, Is.EqualTo(2));
        }

        private static ViewportButtonTransition BeginDrag(MouseComponent mouse, BaseComponent gizmo, Vector2 position)
        {
            Sample(mouse, position, false);
            gizmo.Update(s_frame);
            gizmo.Update(s_frame);
            var press = new ViewportButtonTransition(MouseButton.Left, true, position, ViewportModifiers.None);
            Sample(mouse, position, true, edges: [press]);
            gizmo.Update(s_frame);
            Assert.That(mouse.MouseOwner, Is.SameAs(gizmo));
            Sample(mouse, position + new Vector2(20, 0), true);
            gizmo.Update(s_frame);
            return press;
        }

        private static void InterruptDrag(MouseComponent mouse, BaseComponent gizmo, Vector2 position)
        {
            Sample(mouse, position, false, generation: 1, stillHeld: true);
            Assert.That(mouse.State().LeftButton, Is.EqualTo(ButtonState.Released));
            Assert.That(mouse.LastState().LeftButton, Is.EqualTo(ButtonState.Released));
            gizmo.Update(s_frame);
            gizmo.Update(s_frame);
        }

        private static void EndInterruptedHoldAndPressAgain(MouseComponent mouse, BaseComponent gizmo, Vector2 position,
            ViewportButtonTransition press)
        {
            Sample(mouse, position, true, generation: 1);
            gizmo.Update(s_frame);
            Assert.That(mouse.MouseOwner, Is.Null);
            Sample(mouse, position, false, generation: 1, edges: [press with { IsPressed = false }]);
            gizmo.Update(s_frame);
            Sample(mouse, position, true, generation: 1, edges: [press]);
            gizmo.Update(s_frame);
        }

        private static void Sample(MouseComponent mouse, Vector2 position, bool down, long generation = 0,
            bool stillHeld = false, ViewportButtonTransition[]? edges = null)
        {
            var state = new MouseState((int)position.X, (int)position.Y, 0, down ? ButtonState.Pressed : ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            mouse.UpdateFrame(state, position, edges ?? [], down || stillHeld ? ViewportButtons.Left : ViewportButtons.None, generation);
        }

        private IEditorInterface OpenKitbash() => _runner!.CommandFactory.Create<OpenEditorCommand>().Execute(KitbasherPlugin.KitbashEditor);
        private T Get<T>(IEditorInterface editor) where T : notnull => _runner!.ScopeRepository.GetRequiredService<T>(editor);

        private ArcBallCamera PrepareCamera(IEditorInterface editor)
        {
            var camera = Get<ArcBallCamera>(editor);
            camera.LookAt = Vector3.Zero;
            camera.Yaw = 0;
            camera.Pitch = 0;
            camera.Zoom = 10;
            return camera;
        }

        private static Vector2 Project(ArcBallCamera camera, Vector3 world)
        {
            var screen = camera.GetViewportMetrics().RenderViewport.Project(world, camera.ProjectionMatrix, camera.ViewMatrix, Matrix.Identity);
            return new Vector2(screen.X, screen.Y);
        }

        private static Rmv2MeshNode CreateTriangle(string name, Vector3 position)
        {
            var geometry = new MeshObject(Mock.Of<IGraphicsCardGeometry>(), "")
            {
                VertexArray =
                [
                    Vertex(new Vector3(-0.5f, -0.5f, 0)),
                    Vertex(new Vector3(0.5f, -0.5f, 0)),
                    Vertex(new Vector3(0, 1, 0)),
                ],
                IndexArray = [0, 1, 2],
            };
            geometry.RebuildVertexBuffer();
            return new Rmv2MeshNode(geometry, new WeightedMaterial(), null!, null!) { Name = name, Position = position };
        }

        private static VertexPositionNormalTextureCustom Vertex(Vector3 position) => new()
        {
            Position = new Vector4(position, 1),
            Normal = Vector3.Backward,
            Tangent = Vector3.Right,
            BiNormal = Vector3.Up,
        };
    }
}
