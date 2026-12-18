using Editors.KitbasherEditor.Services;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Commands
{
    public class ObjectEditor
    {
        private readonly IUiCommandFactory _commandFactory;

        public ObjectEditor(IUiCommandFactory commandFactory)
        {
            _commandFactory = commandFactory;
        }

        public void DeleteObject(ObjectSelectionState objectSelectionState)
        {
            var selection = objectSelectionState.CurrentSelection();
            if (selection.Count != 0)
                _commandFactory.CreateWithBuilder<DeleteObjectsCommand>().Configure(x => x.Configure(selection)).BuildAndExecute();
        }

        public void DuplicateObject(ObjectSelectionState objectSelectionState)
        {
            if (objectSelectionState.CurrentSelection().Count != 0)
            {
                var objectsToCopy = objectSelectionState.CurrentSelection().Select(x => (ISceneNode)x).ToList();
                _commandFactory.CreateWithBuilder<DuplicateObjectCommand>().Configure(x => x.Configure(objectsToCopy)).BuildAndExecute();
            }
        }

        public void DivideIntoSubmeshes(ObjectSelectionState objectSelectionState, bool combineOverlappingVertexes)
        {
            if (objectSelectionState.GetSingleSelectedObject() is IEditableGeometry drawableNode)
                _commandFactory.CreateWithBuilder<DivideObjectIntoSubmeshesCommand>().Configure(x => x.Configure(drawableNode, combineOverlappingVertexes)).BuildAndExecute();
        }

        public bool CombineMeshes(ObjectSelectionState objectSelectionState, out ErrorList errorMessages)
        {
            var objs = objectSelectionState.SelectedObjects()
                .Cast<Rmv2MeshNode>()
                .Where(x => x != null)
                .ToList();

            errorMessages = ModelCombiner.GetVertexLimitErrors(objs);
            if (errorMessages.HasData)
                return false;

            var result = ModelCombiner.HasPotentialCombineMeshes(objs, out errorMessages);
            if (result)
            {
                errorMessages = new ErrorList();
                _commandFactory.CreateWithBuilder<CombineMeshCommand>().Configure(x => x.Configure(objectSelectionState.SelectedObjects())).BuildAndExecute();
            }

            return result;
        }


        public void ReduceMesh(List<Rmv2MeshNode> meshNodes, float factor, bool undoable)
        {
            _commandFactory.CreateWithBuilder<ReduceMeshCommand>()
                .Configure(x => x.Configure(meshNodes, factor))
                .IsUndoable(undoable)
                .BuildAndExecute();
        }

        public void ReduceMesh(Rmv2MeshNode meshNode, float factor, bool undoable) => ReduceMesh(new List<Rmv2MeshNode> { meshNode }, factor, undoable);

        public void GroupItems(ObjectSelectionState selectionState)
        {
            if (selectionState == null)
                return;
            var selectedObjects = selectionState.SelectedObjects();
            if (selectionState == null || selectedObjects.Count == 0)
                return;

            // If all items in same group
            var parents = selectedObjects.Select(x => x.Parent);
            var numDifferentParents = parents.Distinct().Count();
            if (numDifferentParents == 1 && parents.First() is GroupNode groupNode && groupNode.IsUngroupable)
            {
                _commandFactory.CreateWithBuilder<UnGroupObjectsCommand>().Configure(x => x.Configure(parents.First().Parent, selectedObjects, groupNode)).BuildAndExecute();
                return;
            }

            // If there is a group, but not all items are members of it, add them to the group
            if (numDifferentParents == 2)
            {
                var groupParent = parents
                    .Where(x => x is GroupNode)
                    .Select(x => x as GroupNode)
                    .FirstOrDefault(x => x.IsUngroupable);

                var itemsInGroup = groupParent.Children;
                var itemsToAdd = selectedObjects.Where(x => itemsInGroup.Contains(x) == false).ToList();
                _commandFactory.CreateWithBuilder<AddObjectsToGroupCommand>().Configure(x => x.Configure(groupParent, itemsToAdd)).BuildAndExecute();
                return;
            }


            // Default - Create a new group and add all to it
            var parent = selectionState.SelectedObjects().First().Parent;
            if (parent is GroupNode parentGroupNode && parentGroupNode.IsUngroupable)
                parent = parent.Parent;

            _commandFactory.CreateWithBuilder<GroupObjectsCommand>().Configure(x => x.Configure(parent, selectionState.CurrentSelection())).BuildAndExecute();
        }

        /// <summary>Returns whether anything was in another order.</summary>
        public bool SortMeshes(ISceneNode node)
        {
            // Meshes with the same name keep their order
            var children = node.Children.OrderBy(x => x.Name).ToList();
            var hasChanged = children.SequenceEqual(node.Children) == false;
            if (hasChanged)
            {
                foreach (var child in children)
                    node.RemoveObject(child);

                foreach (var child in children)
                    node.AddObject(child);
            }

            foreach (var child in children)
            {
                if (child is GroupNode)
                    hasChanged |= SortMeshes(child);
            }

            return hasChanged;
        }
    }
}
