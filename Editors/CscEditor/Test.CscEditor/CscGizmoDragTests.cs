using Editors.CscEditor;
using Editors.CscEditor.Data;
using Editors.CscEditor.Services;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Services;
using GameWorld.Core.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Shared.Core.Commands;
using Test.TestingUtility.Shared;

namespace Test.CscEditor
{
    /// <summary>The gizmo's drag bracketing (DragStarted/DragCompleted, one undo step per drag),
    /// driven through the handlers the low-level Gizmo calls, without building the widget.</summary>
    [Apartment(ApartmentState.STA)]
    public class CscGizmoDragTests
    {
        // Calls the handlers the widget's StartEvent/StopEvent are wired to
        sealed class DraggableGizmo(ArcBallCamera camera, IMouseComponent mouse, IKeyboardComponent keyboard, RenderEngineComponent renderEngine,
            IDeviceResolver deviceResolver, IGraphicsResourceCreator graphicsResourceCreator, CscPlaybackContext context, CscSceneGraphBuilder sceneBuilder)
            : CscGizmoComponent(camera, mouse, keyboard, renderEngine, deviceResolver, graphicsResourceCreator, context, sceneBuilder)
        {
            public void PressOnWidget() => OnDragStart();
            public void ReleaseOnWidget() => OnDragEnd();
        }

        AssetEditorTestRunner _runner = null!;
        TestMouse _mouse = null!;
        DraggableGizmo _gizmo = null!;
        int _started;
        int _completed;

        [SetUp]
        public void Setup()
        {
            // The Csc editor's own services, apart from a mouse the test holds
            _mouse = new TestMouse();
            _started = _completed = 0;
            _runner = new AssetEditorTestRunner([new CscEditorPlugin()]);
            _runner.CommandFactory.Create<OpenEditorCommand>().Execute(CscEditorPlugin.CscEditor);
            _gizmo = new DraggableGizmo(
                _runner.GetRequiredServiceInCurrentEditorScope<ArcBallCamera>(), _mouse,
                _runner.GetRequiredServiceInCurrentEditorScope<IKeyboardComponent>(),
                _runner.GetRequiredServiceInCurrentEditorScope<RenderEngineComponent>(),
                _runner.GetRequiredServiceInCurrentEditorScope<IDeviceResolver>(),
                _runner.GetRequiredServiceInCurrentEditorScope<IGraphicsResourceCreator>(),
                _runner.GetRequiredServiceInCurrentEditorScope<CscPlaybackContext>(),
                _runner.GetRequiredServiceInCurrentEditorScope<CscSceneGraphBuilder>());
            _gizmo.DragStarted += () => _started++;
            _gizmo.DragCompleted += () => _completed++;
        }

        [TearDown]
        public void DisposeRunner()
        {
            _gizmo.Dispose();
            _runner.Dispose();
        }

        static CscElement Locator() => new() { Kind = CscElementKind.Locator };

        [Test]
        public void A_drag_raises_started_and_completed_once_and_owns_the_mouse_meanwhile()
        {
            _gizmo.SetTarget(Locator());

            _gizmo.PressOnWidget();
            Assert.That(_gizmo.IsDragActive, Is.True);
            Assert.That(_mouse.MouseOwner, Is.SameAs(_gizmo));

            _gizmo.ReleaseOnWidget();
            _gizmo.ReleaseOnWidget();
            Assert.Multiple(() =>
            {
                Assert.That(_started, Is.EqualTo(1));
                Assert.That(_completed, Is.EqualTo(1));
                Assert.That(_gizmo.IsDragActive, Is.False);
                Assert.That(_mouse.MouseOwner, Is.Null);
            });
        }

        [Test]
        public void Changing_the_target_mid_drag_ends_the_step_and_ignores_the_rest_of_the_held_drag()
        {
            _gizmo.SetTarget(Locator());
            _gizmo.PressOnWidget();

            _gizmo.SetTarget(Locator());
            Assert.That(_completed, Is.EqualTo(1));
            Assert.That(_gizmo.IsDragActive, Is.False);

            // Still holding the button: the Gizmo widget keeps dragging, but nothing starts.
            _gizmo.PressOnWidget();
            Assert.That(_started, Is.EqualTo(1));

            // Released: the next press is a new drag.
            _mouse.LeftButton = ButtonState.Released;
            _gizmo.Update(new GameTime());
            _mouse.LeftButton = ButtonState.Pressed;
            _gizmo.PressOnWidget();
            Assert.That(_started, Is.EqualTo(2));
        }

        [Test]
        public void Losing_the_mouse_to_another_component_ends_the_drag()
        {
            _gizmo.SetTarget(Locator());
            _gizmo.PressOnWidget();

            _mouse.MouseOwner = null;
            _gizmo.Update(new GameTime());

            Assert.That(_completed, Is.EqualTo(1));
            Assert.That(_gizmo.IsDragActive, Is.False);
        }

        [Test]
        public void Turning_the_gizmo_off_mid_drag_ends_the_drag()
        {
            _gizmo.SetTarget(Locator());
            _gizmo.PressOnWidget();

            _gizmo.Disable();

            Assert.That(_completed, Is.EqualTo(1));
        }
    }
}
