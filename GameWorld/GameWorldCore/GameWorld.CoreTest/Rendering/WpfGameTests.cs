using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GameWorld.Core.Rendering;
using GameWorld.Core.WpfWindow;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
using Shared.Core.Services;
using Test.TestingUtility.Shared;

namespace GameWorld.CoreTest.Rendering
{
    /// <summary>A whole 3D view in an off-screen window. Ignored where <see cref="D3D11HostTests"/> is.</summary>
    [Apartment(ApartmentState.STA)]
    internal class WpfGameTests
    {
        // The shared device outlives the views, so one library serves them all, as in the app
        static readonly ResourceLibrary s_library = new(null!);

        sealed class View : IDisposable
        {
            public Mock<IStandardDialogs> Dialogs { get; } = new();
            public WpfGame Game { get; }
            readonly GraphicsResourceCreator _resources;
            readonly Window _window;

            public View()
            {
                var logger = new Mock<IScopedLogger>();
                logger.Setup(x => x.ForContext<GraphicsResourceCreator>()).Returns(Serilog.Core.Logger.None);
                _resources = new GraphicsResourceCreator(() => Game!.GraphicsDevice, logger.Object);
                Game = new WpfGame(s_library, Dialogs.Object, Mock.Of<IEventHub>(), _resources, new LocalizationManager(), WpfGameMock.FindContentFolder());
                try
                {
                    Game.ForceEnsureCreated();
                }
                catch (SharpDX.SharpDXException e)
                {
                    Assert.Ignore($"No shared Direct3D device here: {e.Message}");
                }
                _window = new Window { Left = -10000, Top = -10000, Width = 300, Height = 200, Content = Game, ShowActivated = false, ShowInTaskbar = false };
            }

            public void Show() => _window.Show();

            public void Dispose()
            {
                _window.Content = null;
                _window.Close();
                Game.Dispose();
                _resources.Dispose();
            }
        }

        sealed class TestComponent : DrawableComponent, IDisposable
        {
            public bool Fails { get; set; }
            public int Frames { get; private set; }
            public bool IsDisposed { get; private set; }

            public override void Draw(GameTime gameTime)
            {
                Frames++;
                if (Fails)
                    throw new InvalidOperationException("A broken frame");
            }

            public void Dispose() => IsDisposed = true;
        }

        abstract class DrawableComponent : IGameComponent, IDrawable
        {
            public int DrawOrder => 0;
            public bool Visible => true;
            public event EventHandler<EventArgs>? DrawOrderChanged { add { } remove { } }
            public event EventHandler<EventArgs>? VisibleChanged { add { } remove { } }
            public void Initialize() { }
            public abstract void Draw(GameTime gameTime);
        }

        static void Pump(TimeSpan time, Func<bool>? done = null)
        {
            var frame = new DispatcherFrame();
            var end = DateTime.UtcNow + time;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            timer.Tick += (_, _) => frame.Continue = DateTime.UtcNow < end && done?.Invoke() != true;
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }

        [Test]
        public void AFailingFrame_StopsDrawingUntilTheViewIsClicked()
        {
            using var view = new View();
            var component = view.Game.AddComponent(new TestComponent());
            view.Show();
            Pump(TimeSpan.FromSeconds(5), () => component.Frames > 2);
            if (component.Frames == 0)
                Assert.Ignore("WPF draws no frames here");

            component.Fails = true;
            Pump(TimeSpan.FromSeconds(5), () => view.Dialogs.Invocations.Count > 0);
            var frames = component.Frames;
            view.Game.Visibility = Visibility.Collapsed;
            Pump(TimeSpan.FromMilliseconds(100));
            view.Game.Visibility = Visibility.Visible;
            Pump(TimeSpan.FromMilliseconds(400));

            view.Dialogs.Verify(x => x.ShowExceptionWindow(It.IsAny<Exception>(), It.IsAny<string>()), Times.Once);
            Assert.That(component.Frames, Is.EqualTo(frames));

            component.Fails = false;
            view.Game.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseDownEvent });
            Pump(TimeSpan.FromSeconds(5), () => component.Frames > frames);
            Assert.That(component.Frames, Is.GreaterThan(frames));
        }

        [Test]
        public void ClosingIt_FreesItsFont_AndLeavesTheComponentsToTheirScope()
        {
            var view = new View();
            var component = view.Game.AddComponent(new TestComponent());
            var font = view.Game.Content.Load<SpriteFont>("Fonts//DefaultFont");

            view.Dispose();

            Assert.That(font.Texture.IsDisposed, Is.True);
            Assert.That(component.IsDisposed, Is.False);
        }

        [Test]
        public void AClosedView_IsNotKeptAliveByTheSharedDevice()
        {
            var view = OpenAndClose();
            Pump(TimeSpan.FromMilliseconds(200));
            for (var i = 0; i < 3 && view.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Pump(TimeSpan.FromMilliseconds(50));
            }
            Assert.That(view.IsAlive, Is.False);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference OpenAndClose()
        {
            var view = new View();
            view.Dispose();
            return new WeakReference(view.Game);
        }
    }
}
