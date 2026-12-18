using Editors.KitbasherEditor.Commands;
using Editors.KitbasherEditor.Core.MenuSystem;
using Editors.KitbasherEditor.Events;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.SceneNodes;
using Shared.Core.Events;
using Shared.Core.Services;

namespace Editors.KitbasherEditor.UiCommands
{
    public class CreateStaticMeshCommand : ITransientKitbasherUiCommand
    {
        public string ToolTip { get; set; } = "Convert the selected mesh at at the given animation frame into a static mesh";
        public ActionEnabledRule EnabledRule => ActionEnabledRule.AtleastOneObjectSelected;
        public Hotkey? HotKey { get; } = null;

        private readonly AnimationsContainerComponent _animationsContainerComponent;
        private readonly SelectionManager _selectionManager;
        private readonly IUiCommandFactory _commandFactory;
        private readonly SceneManager _sceneManager;
        private readonly IStandardDialogs _standardDialogs;
        private readonly LocalizationManager _localizationManager;
        private readonly IEventHub _eventHub;

        public CreateStaticMeshCommand(AnimationsContainerComponent animationsContainerComponent, SelectionManager selectionManager, IUiCommandFactory commandFactory, SceneManager sceneManager, IStandardDialogs standardDialogs, LocalizationManager localizationManager, IEventHub eventHub)
        {
            _animationsContainerComponent = animationsContainerComponent;
            _selectionManager = selectionManager;
            _commandFactory = commandFactory;
            _sceneManager = sceneManager;
            _standardDialogs = standardDialogs;
            _localizationManager = localizationManager;
            _eventHub = eventHub;
        }

        public void Execute()
        {
            // Get the frame
            var animationPlayers = _animationsContainerComponent;
            var mainPlayer = animationPlayers.Get("MainPlayer");

            var frame = mainPlayer.GetCurrentAnimationFrame();
            if (frame == null)
            {
                _standardDialogs.ShowDialogBox(_localizationManager.Get("KitbasherTool.AnimationNeeded"), _localizationManager.Get("Dialog.ErrorTitle"));
                return;
            }

            var state = _selectionManager.GetState<ObjectSelectionState>();
            var selectedObjects = state.SelectedObjects();
            var meshes = new List<Rmv2MeshNode>();

            var groupNodeContainer = new GroupNode("staticMesh");
            var root = _sceneManager.GetNodeByName<MainEditableNode>(SpecialNodes.EditableModel);
            var lod0 = root.GetLodNodes()[0];
            lod0.AddObject(groupNodeContainer);
            foreach (var obj in selectedObjects)
            {
                if (obj is Rmv2MeshNode meshNode)
                {
                    var cpy = SceneNodeHelper.CloneNode(meshNode);
                    groupNodeContainer.AddObject(cpy);
                    meshes.Add(cpy);
                }
            }

            _commandFactory.CreateWithBuilder<CreateAnimatedMeshPoseCommand>()
                .IsUndoable(false)
                .Configure(x => x.Configure(meshes, frame, true))
                .BuildAndExecute();

            _eventHub.Publish(new KitbashPanelEditedEvent(groupNodeContainer));
        }
    }
}
