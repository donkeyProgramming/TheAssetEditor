using GameWorld.Core.SceneNodes;

namespace Editors.KitbasherEditor.Commands
{
    /// <summary>The nodes a command took out of the scene tree, so that undoing it puts them back where they were.</summary>
    public class RemovedNodes
    {
        private readonly Stack<(ISceneNode Node, ISceneNode Parent, int Index)> _nodes = [];

        public void Remove(ISceneNode node)
        {
            _nodes.Push((node, node.Parent, node.Parent.Children.IndexOf(node)));
            node.Parent.RemoveObject(node);
        }

        /// <summary>Take out whatever the command added first.</summary>
        public void Restore()
        {
            // Last removed first, so that each index is the one the node had when it was removed. Changes that can't be
            // undone, such as deleting the LODs, may have left fewer nodes since.
            while (_nodes.TryPop(out var removed))
                removed.Parent.InsertObject(Math.Clamp(removed.Index, 0, removed.Parent.Children.Count), removed.Node);
        }
    }
}
