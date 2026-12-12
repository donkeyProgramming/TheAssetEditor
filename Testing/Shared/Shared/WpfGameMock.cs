using System.Windows;
using GameWorld.Core.WpfWindow;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Test.TestingUtility.TestUtility;

namespace Test.TestingUtility.Shared
{
    public class WpfGameMock : IWpfGame
    {
        static GraphicsDeviceServiceMock? s_instance;
        static ContentManager? s_contentManager;
        private readonly FrameworkElement? _focusElement;

        public ContentManager Content { get; set; }
        public GraphicsDevice GraphicsDevice { get; private set; }
        public List<IGameComponent> Components { get; } = [];

        public WpfGameMock() : this(null) { }

        public WpfGameMock(FrameworkElement? focusElement)
        {
            _focusElement = focusElement;
            if (s_instance == null)
            {
                var mock = new GraphicsDeviceServiceMock();
                var services = new GameServiceContainer();
                services.AddService<IGraphicsDeviceService>(mock);
                s_instance = mock;
                s_contentManager = new ContentManager(services, FindContentFolder());
            }


            GraphicsDevice = s_instance.GraphicsDevice;
            Content = s_contentManager!;
        }

        // The built shaders and fonts are copied next to the test assemblies. Failing that, ContentProject's own
        // output for the configuration and framework the tests were built for, never a hard-coded Debug
        public static string FindContentFolder()
        {
            var testOutput = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            var besideTests = Path.Combine(testOutput, "Content");
            if (Directory.Exists(besideTests))
                return besideTests;

            var framework = Path.GetFileName(testOutput);
            var configuration = Path.GetFileName(Path.GetDirectoryName(testOutput));
            // GetDataFolder throws for a missing folder, so only ask it for one that is always there
            var contentProject = Path.Combine(PathHelper.GetDataFolder("GameWorld"), "ContentProject", "bin", configuration!, framework, "Content");
            if (Directory.Exists(contentProject))
                return contentProject;

            throw new DirectoryNotFoundException($"No built content folder at '{besideTests}' or '{contentProject}'. Build GameWorld\\ContentProject.");
        }

        public T AddComponent<T>(T comp) where T : IGameComponent
        {
            comp.Initialize();
            Components.Add(comp);
            return comp;
        }

        public void ForceEnsureCreated()
        {
        }

        public FrameworkElement GetFocusElement() => _focusElement!;

        public void RemoveComponent<T>(T comp) where T : IGameComponent
        {
            Components.Remove(comp);
        }
    }
}
