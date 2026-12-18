using Editors.KitbasherEditor.Core.MenuSystem;
using Editors.KitbasherEditor.Events;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.UiCommands
{
    public class DeleteLodsCommand : ITransientKitbasherUiCommand
    {
        public string ToolTip { get; set; } = "Delete all but first lod";
        public ActionEnabledRule EnabledRule => ActionEnabledRule.Always;
        public Hotkey? HotKey { get; } = null;


        private readonly SceneManager _sceneManager;
        private readonly IEventHub _eventHub;

        public DeleteLodsCommand(SceneManager sceneManager, IEventHub eventHub)
        {
            _sceneManager = sceneManager;
            _eventHub = eventHub;
        }

        public void Execute()
        {
            var rootNode = _sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel);
            var lods = rootNode.GetLodNodes();

            var lodsToGenerate = lods
                .Skip(1)
                .Take(rootNode.Children.Count - 1)
                .ToList();

            // Delete all the lods
            foreach (var lod in lodsToGenerate)
            {
                var itemsToDelete = new List<ISceneNode>();
                foreach (var child in lod.Children)
                    itemsToDelete.Add(child);

                foreach (var child in itemsToDelete)
                    child.Parent.RemoveObject(child);

                if (itemsToDelete.Count != 0)
                    _eventHub.Publish(new KitbashPanelEditedEvent(rootNode));
            }
        }
    }
}
