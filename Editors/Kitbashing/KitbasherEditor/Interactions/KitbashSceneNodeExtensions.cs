using GameWorld.Core.SceneNodes;

namespace Editors.KitbasherEditor.Interactions
{
    internal static class KitbashSceneNodeExtensions
    {
        /// <summary>True when every parent on the way up still lists the node as a child and the top is <paramref name="root"/>, so the node was not removed from the scene.</summary>
        internal static bool IsAttachedTo(this ISceneNode node, ISceneNode root)
        {
            while (node.Parent is { } parent)
            {
                if (!parent.Children.Contains(node))
                    return false;
                node = parent;
            }
            return ReferenceEquals(node, root);
        }
    }
}
