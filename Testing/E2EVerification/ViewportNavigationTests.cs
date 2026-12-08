using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Editors.CscEditor;
using Editors.KitbasherEditor;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Services;
using GameWorld.Core.WpfWindow;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Moq;
using Shared.Core.Commands;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Test.TestingUtility.Shared;

namespace E2EVerification
{
    [Apartment(ApartmentState.STA)]
    public sealed class ViewportNavigationTests
    {
        private static readonly GameTime s_frame = new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(0.25));
        private ViewportNavigationProvider _kitbash = null!;
        private ViewportNavigationProvider _conflict = null!;
        private ViewportNavigationProvider _csc = null!;
        private AssetEditorTestRunner? _runner;
        private bool _toggleProjection;

        [SetUp]
        public void SetUp()
        {
            _toggleProjection = false;
            _kitbash = new ViewportNavigationProvider("kitbash", KitbasherPlugin.KitbashEditor);
            _conflict = new ViewportNavigationProvider("conflict", KitbasherPlugin.KitbashEditor) { IsEnabled = false };
            _csc = new ViewportNavigationProvider("csc", CscEditorPlugin.CscEditor) { IsEnabled = false };
            _runner = new AssetEditorTestRunner(
                [new KitbasherPlugin(), new CscEditorPlugin(), new NavigationPlugin([_kitbash, _conflict, _csc])],
                configureServices: services =>
                {
                    services.RemoveAll<IKeyboardComponent>();
                    services.AddScoped<IKeyboardComponent>(_ =>
                    {
                        var keyboard = new Mock<IKeyboardComponent>();
                        keyboard.Setup(value => value.IsKeyReleased(Keys.NumPad5)).Returns(() => _toggleProjection);
                        return keyboard.Object;
                    });
                    services.RemoveAll<IMouseComponent>();
                    services.AddScoped<IMouseComponent>(sp =>
                    {
                        var game = new Mock<IWpfGame>();
                        var element = new Border();
                        element.Measure(new System.Windows.Size(400, 300));
                        element.Arrange(new Rect(0, 0, 400, 300));
                        game.Setup(value => value.GetFocusElement()).Returns(element);
                        return new MouseComponent(game.Object, sp.GetRequiredService<IScopedLogger>());
                    });
                });
            _runner.CreateCaContainer();
        }

        [TearDown]
        public void TearDown() => _runner?.Dispose();

        [Test]
        public void OpeningStateScopeSwitchConflictAndExternalCameraWrites()
        {
            var kitbash = Open(KitbasherPlugin.KitbashEditor);
            var csc = Open(CscEditorPlugin.CscEditor);
            var host = Get<ViewportNavigationHost>(kitbash);
            var camera = Get<ArcBallCamera>(kitbash);
            var strategy = _kitbash.Instances.Single();
            Assert.Multiple(() =>
            {
                Assert.That(camera.Yaw, Is.EqualTo(1.2f));
                Assert.That(strategy.Initializations, Is.EqualTo(1));
                Assert.That(Get<ViewportNavigationHost>(csc).IsExternalActive, Is.False);
                Assert.That(Get<ArcBallCamera>(csc).Yaw, Is.EqualTo(0.8f));
            });

            Get<IEventHub>(kitbash).Publish(new ChangeViewportEvent(ViewPresetType.Top));
            Get<FocusSelectableObjectService>(kitbash).ResetCamera();
            Assert.That(strategy.Requested, Is.EqualTo(ViewPresetType.Top));
            Assert.That(strategy.Resets, Is.EqualTo(1));
            camera.LookAt = new Vector3(1, 2, 3);
            host.Update(s_frame);
            Assert.That(strategy.Cancellations, Is.EqualTo(1));
            var shown = camera.GetCameraFrame();

            _kitbash.IsEnabled = false;
            host.Update(s_frame);
            Assert.Multiple(() =>
            {
                Assert.That(strategy.Disposed, Is.True);
                Assert.That(host.IsExternalActive, Is.False);
                Assert.That(camera.GetCameraFrame(), Is.EqualTo(shown));
            });

            _kitbash.IsEnabled = true;
            host.Update(s_frame);
            Assert.That(host.IsExternalActive, Is.True);
            Assert.That(_kitbash.Instances.Last().Initializations, Is.Zero);
            _conflict.IsEnabled = true;
            host.Update(s_frame);
            Assert.That(host.IsExternalActive, Is.False);
            Assert.That(_conflict.Instances, Is.Empty);
            Assert.That(camera.GetCameraFrame(), Is.EqualTo(shown));
        }


        [Test]
        public void DisabledOpenPreservesNativeDefaultsAndFirstToggleAfterHandoffUsesActualProjection()
        {
            _kitbash.IsEnabled = false;
            var editor = Open(KitbasherPlugin.KitbashEditor);
            var camera = Get<ArcBallCamera>(editor);
            var host = Get<ViewportNavigationHost>(editor);
            var native = Get<ViewportSelector>(editor);

            Assert.That(camera.Yaw, Is.EqualTo(0.8f));
            Assert.That(_kitbash.Instances, Is.Empty);

            _kitbash.IsEnabled = true;
            host.Update(s_frame);
            Assert.That(camera.TryApplyNavigationState(camera.CaptureNavigationState() with
            {
                ProjectionType = ProjectionType.Orthographic,
                OrthoSize = 8
            }), Is.True);
            var shown = camera.ViewMatrix;
            _kitbash.IsEnabled = false;
            host.Update(s_frame);
            native.Update(s_frame);
            Assert.That(camera.ViewMatrix, Is.EqualTo(shown));

            _toggleProjection = true;
            host.Update(s_frame);
            native.Update(s_frame);
            _toggleProjection = false;
            native.Update(s_frame);
            Assert.That(camera.CurrentProjectionType, Is.EqualTo(ProjectionType.Perspective));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CscMatrixOverridesBypassEvenAnExplicitlyMatchingProvider(bool projection)
        {
            _csc.IsEnabled = true;
            var editor = Open(CscEditorPlugin.CscEditor);
            var host = Get<ViewportNavigationHost>(editor);
            var camera = Get<ArcBallCamera>(editor);
            var state = camera.CaptureNavigationState();
            var previous = _csc.Instances.Single();
            if (projection)
                camera.ProjectionMatrixOverride = Matrix.CreateOrthographic(4, 4, 0.1f, 100);
            else
                camera.ViewMatrixOverride = Matrix.CreateLookAt(new Vector3(1, 2, 3), Vector3.Zero, Vector3.Up);
            host.Update(s_frame);
            Assert.Multiple(() =>
            {
                Assert.That(host.IsExternalActive, Is.False);
                Assert.That(previous.Disposed, Is.True);
                Assert.That(camera.CaptureNavigationState(), Is.EqualTo(state));
            });

            camera.ProjectionMatrixOverride = null;
            camera.ViewMatrixOverride = null;
            host.Update(s_frame);
            Assert.That(host.IsExternalActive, Is.True);
            Assert.That(camera.CaptureNavigationState(), Is.EqualTo(state));
        }

        [TestCase(1f)]
        [TestCase(1.5f)]
        [TestCase(2f)]
        public void AxisPressConsumesModelClickAndModelOwnerBlocksMiddleAndWheel(float scale)
        {
            var editor = Open(KitbasherPlugin.KitbashEditor);
            var host = Get<ViewportNavigationHost>(editor);
            var game = Get<IWpfGame>(editor);
            var oldViewport = game.GraphicsDevice.Viewport;
            try
            {
                var viewport = new Microsoft.Xna.Framework.Graphics.Viewport(0, 0, (int)(400 * scale), (int)(300 * scale));
                game.GraphicsDevice.Viewport = viewport;
                var mouse = (MouseComponent)Get<IMouseComponent>(editor);
                var gizmo = Get<ViewportGizmo>(editor);
                var axis = new Vector2((viewport.Width - 55) / scale, 55 / scale);
                Assert.That(gizmo.HitTestAxis(axis), Is.Not.EqualTo(NavigationAxis.None));
                var press = new ViewportButtonTransition(MouseButton.Left, true, axis, ViewportModifiers.None);
                mouse.UpdateFrame(default, axis, [press, press with { IsPressed = false }], ViewportButtons.None, 0);
                host.Update(s_frame);
                Get<GameWorld.Core.Components.Selection.SelectionComponent>(editor).Update(s_frame);

                var strategy = _kitbash.Instances.Single();
                Assert.Multiple(() =>
                {
                    Assert.That(strategy.AxisCaptured, Is.True);
                    Assert.That(mouse.IsMouseButtonPressed(MouseButton.Left), Is.False);
                    Assert.That(mouse.IsMouseButtonReleased(MouseButton.Left), Is.False);
                    Assert.That(mouse.MouseOwner, Is.Null);
                });

                mouse.MouseOwner = new BaseComponent();
                var middle = new ViewportButtonTransition(MouseButton.Middle, true, axis, ViewportModifiers.None);
                var held = new MouseState((int)axis.X, (int)axis.Y, 120, ButtonState.Pressed, ButtonState.Pressed,
                    ButtonState.Released, ButtonState.Released, ButtonState.Released);
                mouse.UpdateFrame(held, axis, [middle], ViewportButtons.Left | ViewportButtons.Middle, 0);
                host.Update(s_frame);
                Assert.Multiple(() =>
                {
                    Assert.That(strategy.LastFrame.IsPointerAvailable, Is.False);
                    Assert.That(strategy.LastFrame.WheelDelta, Is.Zero);
                    Assert.That(strategy.LastFrame.ButtonTransitions.IsEmpty, Is.True);
                    Assert.That(mouse.IsMouseButtonDown(MouseButton.Left), Is.True);
                    Assert.That(mouse.IsMouseButtonPressed(MouseButton.Middle), Is.True);
                });
            }
            finally { game.GraphicsDevice.Viewport = oldViewport; }
        }

        private IEditorInterface Open(EditorId id) => _runner!.CommandFactory.Create<OpenEditorCommand>().Execute(id);
        private T Get<T>(IEditorInterface editor) where T : notnull => _runner!.ScopeRepository.GetRequiredService<T>(editor);

        private sealed class NavigationPlugin(IViewportNavigationProvider[] providers) : AssetEditorPlugin
        {
            public override PluginInfo Info => new("viewport-navigation-tests", "Viewport navigation tests");

            public override void ConfigureServices(IServiceCollection services)
            {
                foreach (var provider in providers)
                    services.AddSingleton(provider);
            }
        }

        private sealed class ViewportNavigationProvider(string id, EditorId editor) : IViewportNavigationProvider
        {
            public string Id => id;
            public bool IsEnabled { get; set; } = true;
            public bool Supports(EditorId editorId) => editorId == editor;
            public List<Strategy> Instances { get; } = [];

            public IViewportNavigation Create(ViewportNavigationContext context)
            {
                var strategy = new Strategy(context);
                Instances.Add(strategy);
                return strategy;
            }
        }

        private sealed class Strategy(ViewportNavigationContext context) : IViewportNavigation
        {
            public int Initializations { get; private set; }
            public int Cancellations { get; private set; }
            public bool Disposed { get; private set; }
            public bool AxisCaptured { get; private set; }
            public int Resets { get; private set; }
            public ViewPresetType? Requested { get; private set; }
            public ViewportNavigationFrame LastFrame { get; private set; }

            public void ApplyInitialCameraState()
            {
                Initializations++;
                var initial = context.Camera.CaptureNavigationState() with
                {
                    Yaw = 1.2f, Pitch = 1.7f, UseOrbitUp = true, OrthoSize = 5, ProjectionType = ProjectionType.Orthographic
                };
                context.Camera.TryApplyNavigationState(initial);
            }

            public void Update(in ViewportNavigationFrame frame)
            {
                LastFrame = frame;
                foreach (var edge in frame.ButtonTransitions.Span)
                    if (edge.Button == MouseButton.Left && edge.IsPressed && context.HitTestAxis(edge.LogicalPosition) != NavigationAxis.None)
                        AxisCaptured = context.TryCapturePointer(edge.Button, ViewportPointerCaptureMode.UntilRelease);
            }

            public void RequestView(ViewPresetType view) => Requested = view;
            public void FrameBounds(in BoundingBox bounds) { }
            public void Reset() => Resets++;
            public void CancelTransition() => Cancellations++;
            public void Dispose() => Disposed = true;
        }
    }
}
