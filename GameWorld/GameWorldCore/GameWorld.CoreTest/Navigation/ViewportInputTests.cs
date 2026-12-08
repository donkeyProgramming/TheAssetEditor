using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GameWorld.Core.Components.Input;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.WpfWindow;
using GameWorld.Core.WpfWindow.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Moq;
using Shared.Core.ErrorHandling;
using MouseButton = GameWorld.Core.Components.Input.MouseButton;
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
