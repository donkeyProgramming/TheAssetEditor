using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Commands
{
    public class DeleteObjectsCommand : IAeUndoCommandCommand
    {
        private readonly ILogger _logger;
        private readonly SelectionManager _selectionManager;
        
        List<ISceneNode> _itemsToDelete = [];
        readonly RemovedNodes _removedNodes = new();
        ISelectionState? _oldState;

        public string HintText { get => "Delete Object"; }
        public bool IsMutation => _itemsToDelete.Any(SceneNodeHelper.IsPartOfEditableModel);

        public DeleteObjectsCommand(SelectionManager selectionManager, IScopedLogger scopedLogger)
        {
            _logger = scopedLogger.ForContext<DeleteObjectsCommand>();
            _selectionManager = selectionManager;
        }

        public void Configure(List<ISelectable> itemsToDelete)
        {
            _itemsToDelete = new List<ISceneNode>(itemsToDelete.Select(x => x));
        }

        public void Configure(ISceneNode itemToDelete)
        {
            _itemsToDelete = [itemToDelete];
        }

        public void Execute()
        {
            _oldState = _selectionManager.GetStateCopy();

            _logger.Here().Information($"Command info - Items[{string.Join(',', _itemsToDelete.Select(x => x.Name))}]");
            foreach (var item in _itemsToDelete)
                _removedNodes.Remove(item);

            _selectionManager.CreateSelectionSate(GeometrySelectionMode.Object, null);
        }

        public void Undo()
        {
            _removedNodes.Restore();

            _selectionManager.SetState(_oldState!);
        }
    }
}
