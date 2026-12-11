using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.WpfWindow
{
    public class DeviceResolver : IDeviceResolver
    {
        private readonly IWpfGame _scene;
        public DeviceResolver(IWpfGame game)
        {
            _scene = game;
        }

        public GraphicsDevice Device { get => _scene.GraphicsDevice; }
    }
}
