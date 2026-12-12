using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.WpfWindow;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Moq;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
using MouseButton = GameWorld.Core.WpfWindow.Input.MouseButton;
using Keyboard = System.Windows.Input.Keyboard;

namespace GameWorld.Core.Test.Navigation
{
    [Apartment(ApartmentState.STA)]
    public class ViewportInputTests
    {
        [TestCase(Key.LeftAlt, Keys.LeftAlt)]
        [TestCase(Key.RightAlt, Keys.RightAlt)]
        [TestCase(Key.LeftShift, Keys.LeftShift)]
        [TestCase(Key.RightShift, Keys.RightShift)]
        [TestCase(Key.LeftCtrl, Keys.LeftControl)]
        [TestCase(Key.RightCtrl, Keys.RightControl)]
        public void FocusSeedsHeldModifiersWithoutKeyTransitions(Key physicalKey, Keys viewportKey)
        {
            var element = new Border();
            var outside = new Border();
            using var keyboard = new WpfKeyboard(Game(element), key => key == physicalKey || key == Key.F4);
            Assert.That(keyboard.GetState().IsKeyUp(viewportKey), Is.True);

            element.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, outside, element)
                { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
            Assert.Multiple(() =>
            {
                Assert.That(keyboard.GetState().GetPressedKeys(), Is.EqualTo(new[] { viewportKey }));
                Assert.That(keyboard.DrainTransitions(), Is.Empty);
            });

            element.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, element, outside)
                { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            Assert.Multiple(() =>
            {
                Assert.That(keyboard.GetState().GetPressedKeys(), Is.Empty);
                Assert.That(keyboard.DrainTransitions(), Is.Empty);
            });
        }

        [TestCase("Microsoft.VisualStudio.DesignTools.WpfTap.WpfVisualTreeService.Adorners.AdornerWindow", false)]
        [TestCase("Microsoft.VisualStudio.DesignTools.WpfTap.WpfVisualTreeService.Adorners.AdornerWindowOther", true)]
        public void OcclusionFilterOnlyExcludesTheVisualStudioAdorner(string windowType, bool occludes)
        {
            var window = new NamedWindow(windowType);
            Assert.That(WpfMouse.IsInputOccludingWindow(window), Is.EqualTo(occludes));
            window.Close();
        }

        [Test]
        public void KeyQueueKeepsShortPressAndModifierSnapshotsAndDropsPendingInputOnUnload()
        {
            var element = new Border();
            using var keyboard = new WpfKeyboard(Game(element));
            keyboard.RecordTransition(Keys.NumPad1, true, ViewportModifiers.Control);
            keyboard.RecordTransition(Keys.NumPad1, true, ViewportModifiers.Control);
            keyboard.RecordTransition(Keys.NumPad1, false, ViewportModifiers.Shift);
            Assert.That(keyboard.DrainTransitions(), Is.EqualTo(new[]
            {
                new ViewportKeyTransition(Keys.NumPad1, true, ViewportModifiers.Control),
                new ViewportKeyTransition(Keys.NumPad1, false, ViewportModifiers.Shift)
            }));

            keyboard.RecordTransition(Keys.F4, true, ViewportModifiers.None);
            element.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            Assert.That(keyboard.DrainTransitions(), Is.Empty);
            Assert.That(keyboard.GetState().IsKeyUp(Keys.F4), Is.True);
        }

        [Test]
        public void CaptureMasksSameFramePressAndReleaseAndNeedsNewPressAfterHandoff()
        {
            using var mouse = new MouseComponent(Game(new Border()), Mock.Of<IScopedLogger>());
            var position = new Vector2(30, 40);
            var press = new ViewportButtonTransition(MouseButton.Middle, true, position, ViewportModifiers.Shift);
            var release = press with { IsPressed = false };
            mouse.UpdateFrame(default, position, [press, release], ViewportButtons.None, 0);
            Assert.That(mouse.NavigationTransitions, Is.EqualTo(new[] { press, release }));
            Assert.That(mouse.TryCaptureNavigation(MouseButton.Middle, ViewportPointerCaptureMode.UntilRelease), Is.True);
            mouse.FinishNavigationFrame();
            var completedGeneration = mouse.InputGeneration;
            mouse.ReleaseNavigationCapture();
            Assert.That(mouse.InputGeneration, Is.EqualTo(completedGeneration));
            Assert.Multiple(() =>
            {
                Assert.That(mouse.IsMouseButtonPressed(MouseButton.Middle), Is.False);
                Assert.That(mouse.IsMouseButtonDown(MouseButton.Middle), Is.False);
                Assert.That(mouse.IsMouseButtonReleased(MouseButton.Middle), Is.False);
            });

            var down = new MouseState(30, 40, 0, ButtonState.Released, ButtonState.Pressed, ButtonState.Released,
                ButtonState.Released, ButtonState.Released);
            mouse.UpdateFrame(down, position, [press], ViewportButtons.Middle, 0);
            mouse.RebaseNavigationInput();
            var generation = mouse.InputGeneration;
            mouse.UpdateFrame(default, position, [release], ViewportButtons.None, 0);
            Assert.That(mouse.NavigationTransitions, Is.Empty);
            mouse.UpdateFrame(down, position, [press], ViewportButtons.Middle, 0);
            Assert.That(mouse.NavigationTransitions, Is.EqualTo(new[] { press }));
            mouse.UpdateFrame(default, position, [], ViewportButtons.Middle, 1);
            Assert.That(mouse.InputGeneration, Is.GreaterThan(generation));
            Assert.That(mouse.NavigationButtons, Is.EqualTo(ViewportButtons.None));
        }

        [TestCase(100, 296)]
        [TestCase(299, 103)]
        public void PhysicalWarpRebasesWithoutAddingToMotion(int edge, int expected)
        {
            var target = WpfMouse.WrapCoordinate(edge, 100, 300);
            Assert.That(target, Is.EqualTo(expected));
            var motion = new WpfMouse.ContinuousPointerMotion(new Vector2(edge + 1, 5));
            motion.Observe(new Vector2(edge, 7));
            motion.Rebase(new Vector2(target, 7));
            motion.Observe(new Vector2(target, 7));
            Assert.That(motion.Drain(), Is.EqualTo(new Vector2(-1, 2)));
            Assert.That(motion.Drain(), Is.EqualTo(Vector2.Zero));
        }

        [TestCase(Keys.Q)]
        [TestCase(Keys.W)]
        [TestCase(Keys.E)]
        [TestCase(Keys.R)]
        public void ModelKeysKeepOwnershipUntilReleaseEvenWhenTheRouteDetaches(Keys key)
        {
            var ownership = new ViewportKeyOwnership();
            var calls = 0;
            Assert.That(ownership.Route(key, true, false, () => { calls++; return true; }), Is.True);
            Assert.That(ownership.Route(key, true, true, () => throw new InvalidOperationException()), Is.True);
            Assert.That(ownership.Route(key, false, false, () => { calls++; return false; }), Is.True);
            Assert.That(calls, Is.EqualTo(2));
            Assert.That(ownership.Route(key, true, false, () => false), Is.False);
            Assert.That(ownership.Route(key, false, false, () => throw new InvalidOperationException()), Is.False);
        }

        [TestCase(Key.A, ModifierKeys.Control)]
        [TestCase(Key.V, ModifierKeys.Control)]
        [TestCase(Key.Tab, ModifierKeys.None)]
        [TestCase(Key.Back, ModifierKeys.None)]
        public void TextEditorsKeepTheirKeyboardRoute(Key key, ModifierKeys modifiers)
        {
            var viewport = new Border();
            var ownership = new ViewportKeyOwnership();
            var virtualKey = (Keys)KeyInterop.VirtualKeyFromKey(key);
            FrameworkElement[] editors = [new TextBox(), new ComboBox { IsEditable = true }, new MenuItem()];
            foreach (var source in editors)
            {
                Assert.That(WpfKeyboard.IsViewportEvent(viewport, false, source), Is.False, $"{modifiers} + {key}");
                Assert.That(WpfKeyboard.IsViewportEvent(viewport, true, source), Is.False);
            }
            Assert.That(WpfKeyboard.IsViewportEvent(viewport, false, viewport), Is.False);
            Assert.That(WpfKeyboard.IsViewportEvent(viewport, true, viewport), Is.True);
            Assert.That(ownership.Route(virtualKey, true, false, () => false), Is.False);
        }

        [TestCase(ViewportPointerCaptureMode.UntilRelease)]
        [TestCase(ViewportPointerCaptureMode.ContinuousWrap)]
        public void ModelingLeaseBlocksNativeWheelAndKeepsTerminatingClickOutOfBothRoutes(ViewportPointerCaptureMode mode)
        {
            using var mouse = new MouseComponent(Game(new Border()), Mock.Of<IScopedLogger>());
            using var camera = new ArcBallCamera(null!, mouse);
            var controller = new CameraController(camera, mouse, Mock.Of<IKeyboardComponent>(), new ViewportNavigationState());
            var position = new Vector2(20, 40);
            var owner = new BaseComponent();
            var leftDown = new MouseState(20, 40, 120, ButtonState.Pressed, ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released);
            var leftUp = new MouseState(20, 40, 120, ButtonState.Released, ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released);
            var press = new ViewportButtonTransition(MouseButton.Left, true, position, ViewportModifiers.None);

            mouse.UpdateFrame(default, position, [], ViewportButtons.None, 0);
            Assert.That(mouse.TryCaptureModel(owner, mode, requested => requested == mode), Is.True);
            mouse.UpdateFrame(leftDown, position, [press], ViewportButtons.Left, 0);
            var zoom = camera.Zoom;
            controller.Update(new GameTime());
            mouse.ConsumeModelButton(MouseButton.Left);
            mouse.ReleaseModelCapture();
            controller.Update(new GameTime());
            Assert.Multiple(() =>
            {
                Assert.That(camera.Zoom, Is.EqualTo(zoom));
                Assert.That(mouse.MouseOwner, Is.Null);
                Assert.That(mouse.IsMouseButtonPressed(MouseButton.Left), Is.False);
                Assert.That(mouse.AvailableNavigationTransitions, Is.Empty);
            });

            mouse.UpdateFrame(leftUp, position, [press with { IsPressed = false }], ViewportButtons.None, 0);
            Assert.That(mouse.IsMouseButtonReleased(MouseButton.Left), Is.False);
            Assert.That(mouse.AvailableNavigationTransitions, Is.Empty);
            mouse.UpdateFrame(leftDown, position, [press], ViewportButtons.Left, 0);
            Assert.That(mouse.IsMouseButtonPressed(MouseButton.Left), Is.True);
            Assert.That(mouse.NavigationBlocked, Is.False);
        }

        [Test]
        public void ModelInputLeavesAltIdleAndPresetsWaitForTheLeaseToEnd()
        {
            using var mouse = new MouseComponent(Game(new Border()), Mock.Of<IScopedLogger>()) { HasModelInput = true };
            using var camera = new ArcBallCamera(null!, mouse);
            var keyboard = new Mock<IKeyboardComponent>();
            keyboard.Setup(input => input.IsKeyDown(Keys.LeftAlt)).Returns(true);
            var navigation = new ViewportNavigationState();
            var controller = new CameraController(camera, mouse, keyboard.Object, navigation);
            controller.Update(new GameTime());
            Assert.That(mouse.MouseOwner, Is.Null);

            var events = new Mock<IEventHub>();
            Action<ChangeViewportEvent>? request = null;
            events.Setup(hub => hub.Register(It.IsAny<object>(), It.IsAny<Action<ChangeViewportEvent>>()))
                .Callback<object, Action<ChangeViewportEvent>>((_, callback) => request = callback);
            var selector = new ViewportSelector(camera, keyboard.Object, mouse, null!, null!, events.Object, navigation);
            Assert.That(mouse.TryCaptureModel(new BaseComponent(), ViewportPointerCaptureMode.UntilRelease, _ => true), Is.True);
            var frame = new GameTime(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(0.5));
            request!(new ChangeViewportEvent(ViewPresetType.Top));
            selector.Update(frame);
            Assert.That(camera.CurrentProjectionType, Is.EqualTo(ProjectionType.Perspective));

            mouse.ReleaseModelCapture();
            mouse.UpdateFrame(default, Vector2.Zero, [], ViewportButtons.None, 0);
            selector.Update(frame);
            Assert.That(camera.CurrentProjectionType, Is.EqualTo(ProjectionType.Perspective));
            request(new ChangeViewportEvent(ViewPresetType.Top));
            selector.Update(frame);
            Assert.That(camera.CurrentProjectionType, Is.EqualTo(ProjectionType.Orthographic));
        }

        private static IWpfGame Game(FrameworkElement element)
        {
            var game = new Mock<IWpfGame>();
            game.Setup(value => value.GetFocusElement()).Returns(element);
            return game.Object;
        }

        private sealed class NamedWindow(string windowType) : Window
        {
            public override string ToString() => windowType;
        }
    }
}
