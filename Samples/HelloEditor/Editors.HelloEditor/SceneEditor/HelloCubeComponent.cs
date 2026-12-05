using GameWorld.Core.Components;
using GameWorld.Core.Components.Rendering;
using GameWorld.Core.Rendering;
using Microsoft.Xna.Framework;

namespace Editors.HelloEditor.SceneEditor
{
    /// <summary>Draws a wireframe cube standing on the grid. Added with AddGameComponent, so it's scoped: each Hello 3D
    /// tab has its own, and no other editor's 3D view gets one.</summary>
    public class HelloCubeComponent(RenderEngineComponent renderEngine) : BaseComponent
    {
        public float Size { get; set; } = 1;

        public override void Draw(GameTime gameTime)
        {
            var transform = Matrix.CreateScale(Size) * Matrix.CreateTranslation(0, Size / 2, 0);
            renderEngine.AddRenderLines(LineHelper.CreateCube(transform, Color.Orange));
        }
    }
}
