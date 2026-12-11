using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Test.TestingUtility.Shared;
using Test.TestingUtility.TestUtility;

namespace GameWorld.Core.Test.Services
{
    // The library is initialised by the first editor that opens a 3D view, with that editor's content manager. Closing
    // that editor removes the graphics device from its services; shaders first needed later must still load.
    public class ResourceLibraryContentTests
    {
        [Test]
        public void A_library_that_failed_to_load_loads_for_the_next_editor()
        {
            var device = new WpfGameMock().GraphicsDevice;
            var library = new ResourceLibrary(null!);

            Assert.That(() => library.Initialize(device, new ContentManager(new GameServiceContainer(), "no such folder")), Throws.Exception);
            library.Initialize(device, new ContentManager(new GameServiceContainer(), WpfGameMock.FindContentFolder()));

            Assert.That(library.GetStaticEffect(ShaderTypes.Particle), Is.Not.Null);
        }

        [Test]
        public void A_shader_first_loaded_after_the_first_editor_closed_still_loads()
        {
            var device = new WpfGameMock().GraphicsDevice;
            var services = new GameServiceContainer();
            services.AddService(typeof(IGraphicsDeviceService), new GraphicsDeviceServiceMock());
            var firstEditorsContent = new ContentManager(services, WpfGameMock.FindContentFolder());

            var library = new ResourceLibrary(null!);
            library.Initialize(device, firstEditorsContent);
            services.RemoveService(typeof(IGraphicsDeviceService)); // what WpfGame.Dispose does

            Assert.That(library.LoadEffect(@"Shaders/Bloom", ShaderTypes.BloomFilter), Is.Not.Null);
        }
    }
}
