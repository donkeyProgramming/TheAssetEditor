using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GameWorld.Core.Rendering;
using GameWorld.Core.WpfWindow;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using Shared.Core.ErrorHandling;

namespace GameWorld.CoreTest.Rendering
{
    /// <summary>The host of a 3D view, in a tab of an off-screen window. Ignored where WPF can't share a texture with
    /// Direct3D 11 or draws no frames, such as a build server without a desktop.</summary>
    [Apartment(ApartmentState.STA)]
    internal class D3D11HostTests
    {
        GraphicsResourceCreator _resources = null!;
        TestHost _host = null!;
        TabControl _tabs = null!;
        Window _window = null!;

        [SetUp]
        public void Setup()
        {
            var logger = new Mock<IScopedLogger>();
            logger.Setup(x => x.ForContext<GraphicsResourceCreator>()).Returns(Serilog.Core.Logger.None);
            _resources = new GraphicsResourceCreator(() => _host.GraphicsDevice, logger.Object);
            _host = new TestHost(_resources);
            try
            {
                _host.ForceEnsureCreated(); // before it has a tab, as editors do
            }
            catch (SharpDX.SharpDXException e)
            {
                Assert.Ignore($"No shared Direct3D device here: {e.Message}");
            }

            _tabs = new TabControl();
            _tabs.Items.Add(new TabItem { Content = _host });
            _tabs.Items.Add(new TabItem { Content = new TextBlock { Text = "Another tab" } });
            _window = new Window { Left = -10000, Top = -10000, Width = 300, Height = 200, Content = _tabs, ShowActivated = false, ShowInTaskbar = false };
        }

        [TearDown]
        public void TearDown()
        {
            _host.Dispose();
            _resources.Dispose();
            _window?.Close();
        }

        // Until done, or for the whole time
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

        void Show()
        {
            _window.Show();
            Pump(TimeSpan.FromSeconds(5), () => _host.Frames > 2);
            if (_host.Frames == 0)
                Assert.Ignore("WPF draws no frames here");
        }

        [Test]
        public void DrawsOnlyWhileItsTabIsInFront()
        {
            Pump(TimeSpan.FromMilliseconds(200));
            Assert.That(_host.Frames, Is.Zero, "before it is in a window");

            Show();
            Assert.That(_host.IsActive, Is.True);

            _tabs.SelectedIndex = 1;
            Pump(TimeSpan.FromMilliseconds(50));
            var frames = _host.Frames;
            Pump(TimeSpan.FromMilliseconds(500));
            Assert.That(_host.Frames, Is.EqualTo(frames), "in a hidden tab");
            Assert.That(_host.IsActive, Is.False);

            _tabs.SelectedIndex = 0;
            Pump(TimeSpan.FromSeconds(5), () => _host.Frames > frames);
            Assert.That(_host.Frames, Is.GreaterThan(frames), "back in front");
            Assert.That(_host.Steps[frames], Is.EqualTo(TimeSpan.Zero), "the time spent hidden isn't added to the animations");
        }

        [Test]
        public void ClosingIt_FreesItsMultisampledBackBuffer()
        {
            Show();
            Assert.That(_host.BackBuffer, Is.Not.Null);
            if (_host.BackBuffer!.MultiSampleCount == 0)
                Assert.Ignore("No multisampling here");

            _host.Dispose();

            Assert.That(_host.BackBuffer.IsDisposed, Is.True);
        }

        sealed class TestHost(IGraphicsResourceCreator resources) : D3D11Host(resources)
        {
            public List<TimeSpan> Steps { get; } = [];
            public int Frames => Steps.Count;
            public RenderTarget2D? BackBuffer { get; private set; }

            // With MSAA, as WpfGraphicsDeviceService asks for
            protected override void Initialize() =>
                RecreateGraphicsDevice(new PresentationParameters { MultiSampleCount = WpfGraphicsDeviceService.MsaaSampleLimit, BackBufferWidth = 16, BackBufferHeight = 16 });

            protected override void Render(GameTime time)
            {
                Steps.Add(time.ElapsedGameTime);
                BackBuffer = (RenderTarget2D)GraphicsDevice.GetRenderTargets()[0].RenderTarget;
            }

            protected override void Dispose(bool disposing) { }
        }
    }
}
