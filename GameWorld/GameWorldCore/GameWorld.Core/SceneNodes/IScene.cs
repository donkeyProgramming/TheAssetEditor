namespace GameWorld.Core.SceneNodes
{
    /// <summary>The scene a node is in, told when nodes are added, removed, shown and hidden. SceneManager is the app's.</summary>
    public interface IScene
    {
        ISceneNode RootNode { get; }
        void TriggerAddObjectEvent(ISceneNode parent, ISceneNode added);
        void TriggerRemoveObjectEvent(ISceneNode parent, ISceneNode toRemove);
        void TriggerVisibilityChangedEvent(ISceneNode node);
    }
}
