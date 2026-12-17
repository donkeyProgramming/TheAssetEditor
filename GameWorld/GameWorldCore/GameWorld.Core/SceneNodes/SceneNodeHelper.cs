namespace GameWorld.Core.SceneNodes
{
    public static class SceneNodeHelper
    {
        public static List<T> GetChildrenOfType<T>(ISceneNode root, Func<ISceneNode, bool> filterFunction = null) where T : ISceneNode
        {
            var output = new List<T>();
            foreach (var child in root.Children)
            {
                if (filterFunction != null)
                {
                    var filterResult = filterFunction(child);
                    if (filterResult == false)
                        continue;
                }

                var res = GetChildrenOfType<T>(child, filterFunction);
                output.AddRange(res);
                if (child is T)
                    output.Add((T)child);
            }
            return output;
        }

        public static T CloneNode<T>(T target) where T : ISceneNode
        {
            var clone = (T)target.CreateCopyInstance();
            target.CopyInto(clone);
            return clone;
        }


        public static T CloneNodeAndChildren<T>(T target) where T : ISceneNode
        {
            var clone = (T)target.CreateCopyInstance();
            target.CopyInto(clone);

            foreach (var child in target.Children)
            {
                var childClone = CloneNodeAndChildren(child);
                clone.Children.Add(childClone);
            }
            return clone;
        }

        public static void MakeNodeEditable(Rmv2ModelNode mainNode, ISceneNode node)
        {

            node.Parent.RemoveObject(node);
            node.ForeachNodeRecursive(x =>
            {
                x.IsEditable = true;
                if (x is Rmv2MeshNode mesh)
                    mesh.IsSelectable = true;
            });

            var editableLod0 = GetOrCreateEditableLod0(mainNode);

            if (node is Rmv2MeshNode meshNode)
            {
                node.Parent.RemoveObject(node);
                editableLod0.AddObject(node);
                meshNode.IsSelectable = true;
                node.IsEditable = true;
                return;
            }

            if (node is Rmv2LodNode lodNode)
            {
                var index = lodNode.LodValue;
                foreach (var lodModel in lodNode.Children)
                {
                    (lodModel as Rmv2MeshNode).IsSelectable = true;
                    editableLod0.AddObject(lodModel);
                }
            }

            if (node is Rmv2ModelNode modelNode)
            {
                MakeModelNodeEditable(mainNode, modelNode);
            }

            if (node is WsModelGroup)
            {
                var child = node.Children.First();
                MakeModelNodeEditable(mainNode, child as Rmv2ModelNode);
            }

        }

        static void MakeModelNodeEditable(Rmv2ModelNode mainNode, Rmv2ModelNode modelNode)
        {
            var editableLod0 = GetOrCreateEditableLod0(mainNode);
            foreach (var lodChild in modelNode.Children)
            {
                if (lodChild is Rmv2LodNode lodNode0)
                {
                    var index = lodNode0.LodValue;
                    foreach (var lodModel in lodNode0.Children)
                    {
                        if (index > 3)
                            continue;
                        (lodModel as Rmv2MeshNode).IsSelectable = true;
                        editableLod0.AddObject(lodModel);
                    }
                    break;
                }
            }

        }

        static Rmv2LodNode GetOrCreateEditableLod0(Rmv2ModelNode mainNode)
        {
            var lodNodes = mainNode.GetLodNodes();
            if (lodNodes.Count != 0)
                return lodNodes[0];

            return mainNode.AddObject(new Rmv2LodNode("Lod 0", 0));
        }

        public static string GetSkeletonName(ISceneNode result)
        {
            var output = new List<string?>();

            var nodeQueue = new Queue<ISceneNode>();
            nodeQueue.Enqueue(result);
            while (nodeQueue.Count != 0)
            {
                var item = nodeQueue.Dequeue();
                foreach (var child in item.Children)
                    nodeQueue.Enqueue(child);

                if (item is Rmv2ModelNode modelNode)
                    output.Add(modelNode.GetMeshNodes(0).FirstOrDefault()?.Geometry.SkeletonName);
            }

            // Blank when no model has one, as for a static model
            return output.FirstOrDefault(x => string.IsNullOrWhiteSpace(x) == false) ?? "";
        }

        // A removed node keeps its parent, so this is also right for one that Undo can bring back
        public static bool IsPartOfEditableModel(ISceneNode node)
        {
            for (var current = node; current != null; current = current.Parent)
            {
                if (current is MainEditableNode)
                    return true;
            }

            return false;
        }

        public static bool AreAllNodesVisible(Rmv2ModelNode searchStart)
        {
            var isAllVisible = true;
            searchStart.GetLodNodes()[0].ForeachNodeRecursive((node) =>
            {
                if (!node.IsVisible)
                    isAllVisible = false;
            });
            return isAllVisible;
        }
    }
}
