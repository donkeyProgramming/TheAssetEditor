using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Commands
{
    public class GroupObjectsCommand : IAeUndoCommandCommand
    {
        SelectionManager _selectionManager;
        ISelectionState _oldState;

        ISceneNode _parent;
        List<ISelectable> _itemsToGroup { get; set; } = new List<ISelectable>();
        readonly RemovedNodes _removedNodes = new();
        bool _takesFromEditableModel;

        public void Configure(ISceneNode parent, List<ISelectable> itemsToGroup)
        {
            _itemsToGroup = itemsToGroup;
            _parent = parent;
        }

        public string HintText { get => "Group Objects"; }
        public bool IsMutation => _takesFromEditableModel || SceneNodeHelper.IsPartOfEditableModel(_parent);


        public GroupObjectsCommand(SelectionManager selectionManager)
        {
            _selectionManager = selectionManager;
        }

        public void Execute()
        {
            _oldState = _selectionManager.GetStateCopy();
            _takesFromEditableModel = _itemsToGroup.Any(SceneNodeHelper.IsPartOfEditableModel);
            var groupNode = _parent.AddObject(new GroupNode("New Group") { IsUngroupable = true, IsSelectable = true, IsLockable = true });

            foreach (var item in _itemsToGroup)
            {
                _removedNodes.Remove(item);
                groupNode.AddObject(item);
            }

            var currentState = _selectionManager.GetState<ObjectSelectionState>();
            currentState.Clear();

            var itemsToSelect = groupNode.Children.Where(x => (x as ISelectable)?.IsSelectable == true).Select(x => x as ISelectable).ToList();
            currentState.ModifySelection(itemsToSelect, false);
        }

        public void Undo()
        {
            var groupNode = _itemsToGroup.First().Parent;

            foreach (var item in _itemsToGroup)
                item.Parent.RemoveObject(item);
            _parent.RemoveObject(groupNode);

            _removedNodes.Restore();

            _selectionManager.SetState(_oldState);
        }
    }

    public class UnGroupObjectsCommand : IAeUndoCommandCommand
    {
        SelectionManager _selectionManager;
        ISelectionState _oldState;

        ISceneNode _parent;
        List<ISelectable> _itemsToUngroup { get; set; } = new List<ISelectable>();
        readonly RemovedNodes _removedNodes = new();
        ISceneNode _oldGroupNode;

        public void Configure(ISceneNode parent, List<ISelectable> itemsToUngroup, ISceneNode groupNode)
        {
            _itemsToUngroup = itemsToUngroup;
            _parent = parent;
            _oldGroupNode = groupNode;
        }


        public string HintText { get => "Ungroup objects"; }
        public bool IsMutation => SceneNodeHelper.IsPartOfEditableModel(_parent);

        public UnGroupObjectsCommand(SelectionManager selectionManager)
        {
            _selectionManager = selectionManager;
        }

        public void Execute()
        {
            _oldState = _selectionManager.GetStateCopy();

            foreach (var item in _itemsToUngroup)
            {
                _removedNodes.Remove(item);
                _parent.AddObject(item);
            }

            if (_oldGroupNode.Children.Count == 0)
                _removedNodes.Remove(_oldGroupNode);

            var currentState = _selectionManager.GetState<ObjectSelectionState>();
            currentState.Clear();
            currentState.ModifySelection(_itemsToUngroup, false);
        }

        public void Undo()
        {
            foreach (var item in _itemsToUngroup)
                item.Parent.RemoveObject(item);

            _removedNodes.Restore();

            _selectionManager.SetState(_oldState);
        }
    }

    public class AddObjectsToGroupCommand : IAeUndoCommandCommand
    {
        ISelectionState _originalSelectionState;

        GroupNode _groupToAddItemsTo;
        private readonly SelectionManager _selectionManager;

        List<ISelectable> _itemsToAdd { get; set; } = new List<ISelectable>();
        readonly RemovedNodes _removedNodes = new();
        bool _takesFromEditableModel;

        public void Configure(GroupNode groupToAddItemsTo, List<ISelectable> itemsToAdd)
        {
            _itemsToAdd = itemsToAdd;
            _groupToAddItemsTo = groupToAddItemsTo;
        }

        public AddObjectsToGroupCommand(SelectionManager selectionManager)
        {
            _selectionManager = selectionManager;
        }

        public string HintText { get => "Add Objects to group"; }
        public bool IsMutation => _takesFromEditableModel || SceneNodeHelper.IsPartOfEditableModel(_groupToAddItemsTo);

        public void Execute()
        {
            // Create undo state
            _originalSelectionState = _selectionManager.GetStateCopy();
            _takesFromEditableModel = _itemsToAdd.Any(SceneNodeHelper.IsPartOfEditableModel);

            // Add itsms to group
            foreach (var item in _itemsToAdd)
            {
                _removedNodes.Remove(item);
                _groupToAddItemsTo.AddObject(item);
            }

            // Select the grouped items
            var currentState = _selectionManager.GetState<ObjectSelectionState>();
            currentState.Clear();
            currentState.ModifySelection(_itemsToAdd, false);
        }

        public void Undo()
        {
            foreach (var item in _itemsToAdd)
                item.Parent.RemoveObject(item);

            _removedNodes.Restore();

            _selectionManager.SetState(_originalSelectionState);
        }
    }
}
