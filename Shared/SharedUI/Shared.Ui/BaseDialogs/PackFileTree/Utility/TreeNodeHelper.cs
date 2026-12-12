using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Utility;

namespace Shared.Ui.BaseDialogs.PackFileTree.Utility
{
    public static class TreeNodeHelper
    {
        public static PackFile? GetPackFile(TreeNode? node)
        {
            if (node == null || node.NodeType != NodeType.File)
                return null;

            var container = GetPackFileContainer(node);
            return container?.FindFile(node.GetFullPath());
        }

        public static IPackFileContainer? GetPackFileContainer(TreeNode? node)
        {
            var root = GetRootNode(node);
            return (root as RootTreeNode)?.Owner;
        }

        public static RootTreeNode? GetRootNode(TreeNode? node)
        {
            var current = node;
            while (current?.Parent != null)
                current = current.Parent;

            return current as RootTreeNode;
        }

        internal static TreeNode FindNode(PackFileBrowserViewModel viewModel, IPackFileContainer container, string fullPathName)
        {
            var root = viewModel.Files.First(x=>(x as RootTreeNode)!.Owner == container);

            var normalizedPath = PathNormalization.NormalizeFileName(fullPathName);
            var splits = normalizedPath.Split('\\');

            TreeNode? currentNode = root;
            for (var i = 0; i < splits.Length; i++)
            {
                var nextNode = currentNode.Children.Where(x => x.Name.Equals(splits[i], StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
                if (nextNode == null)
                    throw new Exception("Could not find node for path: " + fullPathName);


                currentNode = nextNode;
            }

            return currentNode;
        }
    }
}
