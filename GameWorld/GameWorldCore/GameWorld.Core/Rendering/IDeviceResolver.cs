using Microsoft.Xna.Framework.Graphics;

namespace GameWorld.Core.Rendering
{
    public interface IDeviceResolver
    {
        public GraphicsDevice Device { get; }
    }
}
