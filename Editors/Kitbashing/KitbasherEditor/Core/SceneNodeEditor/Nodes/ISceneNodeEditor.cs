using GameWorld.Core.SceneNodes;

namespace Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes
{
    public interface ISceneNodeEditor : IDisposable
    {
        void Initialize(ISceneNode node);
    }
}
