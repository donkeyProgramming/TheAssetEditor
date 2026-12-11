using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;

namespace Shared.Ui.BaseDialogs.PackFileTree.Utility
{
    public static class DropHandler
    {
        public static bool AllowDrop(TreeNode node, TreeNode? targetNode, IPackFileService packFileService)
        {
            if (targetNode == null)
                return false;

            if (node.NodeType != NodeType.File)
                return false;

            var sourceContainer = FindFileOwner(node);
            var targetContainer = FindFileOwner(targetNode);
            if (sourceContainer == null || sourceContainer != targetContainer)
                return false;

            if (sourceContainer.IsReadOnly)
                return false;

            if (targetNode.NodeType == NodeType.File)
                return false;

            if (FindPackFile(node, packFileService) == null)
                return false;

            return true;
        }

        /// <param name="mayReplace">Asked when the folder already has a file of that name; false leaves both where they are</param>
        public static bool Drop(TreeNode node, TreeNode? targetNode, IPackFileService packFileService, Func<IPackFileContainer, string, bool> mayReplace)
        {
            if (targetNode == null)
                return false;

            var container = FindFileOwner(node);
            if (container == null)
                return false;

            var draggedFile = FindPackFile(node, packFileService);
            if (draggedFile == null)
                return false;

            var dropPath = targetNode.GetFullPath();

            var newFullPath = string.IsNullOrWhiteSpace(dropPath)
                ? draggedFile.Name
                : dropPath + "\\" + draggedFile.Name;
            if (string.Equals(newFullPath, packFileService.GetFullPath(draggedFile, container), StringComparison.OrdinalIgnoreCase))
                return false;

            // A folder of that name can't be replaced; a file can, if the user says so
            var replace = false;
            if (container.FindFile(newFullPath) != null)
            {
                if (mayReplace(container, newFullPath) == false)
                    return false;
                replace = true;
            }
            else if (packFileService.IsPathTaken(container, newFullPath))
            {
                return false;
            }

            // Replaced in the same step as the move, so a move that fails leaves the file that was there
            packFileService.MoveFile(container, draggedFile, dropPath, replaceFile: replace);

            return true;
        }

        private static IPackFileContainer? FindFileOwner(TreeNode? node)
        {
            if (node == null)
                return null;

            var root = Utility.TreeNodeHelper.GetRootNode(node);
            return root.Owner;
        }

        private static PackFile? FindPackFile(TreeNode? node, IPackFileService packFileService)
        {
            if (node == null || node.NodeType != NodeType.File)
                return null;

            var container = FindFileOwner(node);
            if (container == null)
                return null;

            return packFileService.FindFile(node.GetFullPath(), container);
        }
    }
}
