namespace GameWorld.Core.SceneNodes
{
    /// <summary>The scene a node is in, told when nodes are added and removed. SceneManager is the app's.</summary>
    public interface IScene
    {
        ISceneNode RootNode { get; }
        void TriggerAddObjectEvent(ISceneNode parent, ISceneNode added);
        void TriggerRemoveObjectEvent(ISceneNode parent, ISceneNode toRemove);
    }
}
