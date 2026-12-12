using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;

namespace Editors.KitbasherEditor.Core.SceneExplorer
{
    /// <summary>Finds the scene explorer row to show for a selection made outside the tree, and opens its parents (#402).</summary>
    public static class SceneExplorerReveal
    {
        /// <summary>The newest pick: the last selected object that wasn't selected before, else the first one still selected.</summary>
        public static ISceneNode? PickNodeToReveal(IReadOnlyList<ISelectable> newSelection, IReadOnlyCollection<ISceneNode> previouslySelected)
        {
            var added = newSelection.OfType<ISceneNode>().LastOrDefault(x => previouslySelected.Contains(x) == false);
            return added ?? newSelection.OfType<ISceneNode>().FirstOrDefault();
        }

        /// <summary>The rows from a root down to <paramref name="target"/>'s row, or null when it has no row.</summary>
        public static List<SceneExplorerNode>? FindPath(IEnumerable<SceneExplorerNode> nodes, ISceneNode target)
        {
            foreach (var node in nodes)
            {
                if (node.Content == target)
                    return [node];

                var path = FindPath(node.Children, target);
                if (path != null)
                {
                    path.Insert(0, node);
                    return path;
                }
            }
            return null;
        }

        /// <summary>Expands every row above the last one in <paramref name="path"/>; the target row itself is left as it is.</summary>
        public static void ExpandAncestors(IReadOnlyList<SceneExplorerNode> path)
        {
            for (var i = 0; i < path.Count - 1; i++)
                path[i].Content.IsExpanded = true;
        }
    }
}
