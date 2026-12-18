using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Core.MenuSystem;
using Editors.KitbasherEditor.Events;
using GameWorld.Core.Components;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.UiCommands
{
    public class SortMeshesCommand : ITransientKitbasherUiCommand
    {
        public string ToolTip { get; set; } = "Sort models by name";
        public ActionEnabledRule EnabledRule => ActionEnabledRule.Always;
        public Hotkey? HotKey { get; } = null;

        private readonly SceneManager _sceneManager;
        private readonly ObjectEditor _objectEditor;
        private readonly IEventHub _eventHub;

        public SortMeshesCommand(SceneManager sceneManager, ObjectEditor objectEditor, IEventHub eventHub)
        {
            _sceneManager = sceneManager;
            _objectEditor = objectEditor;
            _eventHub = eventHub;
        }

        public void Execute()
        {
            var rootNode = _sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel);
            var lod0 = rootNode.GetLodNodes().FirstOrDefault();
            if (lod0 != null && _objectEditor.SortMeshes(lod0))
                _eventHub.Publish(new KitbashPanelEditedEvent(lod0));
        }
    }
}
