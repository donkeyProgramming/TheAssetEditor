using System.Collections.ObjectModel;
using System.Windows.Input;
using Editors.KitbasherEditor.ChildEditors.MeshFitter;
using Editors.KitbasherEditor.ChildEditors.PhotoStudio;
using Editors.KitbasherEditor.ChildEditors.PinTool.UiCommands;
using Editors.KitbasherEditor.ChildEditors.ReRiggingTool;
using Editors.KitbasherEditor.ChildEditors.SaveDialog;
using Editors.KitbasherEditor.ChildEditors.VertexDebugger;
using Editors.KitbasherEditor.Core.MenuBarViews;
using Editors.KitbasherEditor.UiCommands;
using Editors.KitbasherEditor.Interactions;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Services;
using KitbasherEditor.ViewModels.MenuBarViews.Helpers;
using Shared.Core.Events;
using Shared.Core.Services;
using Shared.EmbeddedResources;
using Shared.Ui.Common.MenuSystem;

namespace KitbasherEditor.ViewModels.MenuBarViews
{
    public class MenuBarViewModel : IKeyboardHandler
    {
        public ObservableCollection<ToolbarItem> MenuItems { get; set; } = new ObservableCollection<ToolbarItem>();
        public ObservableCollection<MenuBarButton> CustomButtons { get; set; } = new ObservableCollection<MenuBarButton>();
        public ObservableCollection<MenuBarButton> SidebarButtons { get; set; } = new ObservableCollection<MenuBarButton>();
        public TransformToolViewModel TransformTool { get; set; }
        internal KitbashInteractionHost? InteractionHost { get; set; }

        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly Shared.Core.Events.CommandManager _commandExecutor;
        private readonly MenuItemVisibilityRuleEngine _menuItemVisibilityRuleEngine;
        private readonly ActionHotkeyHandler _hotKeyHandler = new ActionHotkeyHandler();
        private readonly LocalizationManager _localizationManager;
        private readonly Dictionary<Type, MenuAction> _uiCommands = new();

        public MenuBarViewModel(Shared.Core.Events.CommandManager commandExecutor, IEventHub eventHub, MenuItemVisibilityRuleEngine menuItemVisibilityRuleEngine, TransformToolViewModel transformToolViewModel, IUiCommandFactory uiCommandFactory, LocalizationManager localizationManager)
        {
            _commandExecutor = commandExecutor;
            _menuItemVisibilityRuleEngine = menuItemVisibilityRuleEngine;
            _uiCommandFactory = uiCommandFactory;
            _localizationManager = localizationManager;
            TransformTool = transformToolViewModel;

            RegisterActions();
            RegisterHotkeys();
            CustomButtons = CreateButtons();
            SidebarButtons = CreateVerticalButtons();
            MenuItems = CreateToolbarMenu();

            eventHub.Register<CommandStackChangedEvent>(this, OnUndoStackChanged);
            eventHub.Register<SelectionChangedEvent>(this, OnSelectionChanged);
        }

        void RegisterActions()
        {
            RegisterUiCommand<OpenModelCommand>();
            RegisterUiCommand<SaveCommand>();
            RegisterUiCommand<SaveAsCommand>();
            RegisterUiCommand<QuickExportPosedMeshCommand>();

            RegisterUiCommand<BrowseForReferenceCommand>();
            RegisterUiCommand<ImportGeneralReferenceCommand>();
            RegisterUiCommand<ImportKarlHammerReferenceCommand>();
            RegisterUiCommand<ConstructBoxUiCommand>();
            RegisterUiCommand<ConstructPlaneUiCommand>();
            RegisterUiCommand<ConstructSphereUiCommand>();
            
            RegisterUiCommand<DeleteLodsCommand>();    
            RegisterUiCommand<UndoCommand>();
            RegisterUiCommand<SortMeshesCommand>();

            RegisterUiCommand<GroupItemsCommand>();
            RegisterUiCommand<ScaleGizmoUpCommand>();
            RegisterUiCommand<ScaleGizmoDownCommand>();
            RegisterUiCommand<SelectGizmoModeCommand>();
            RegisterUiCommand<MoveGizmoModeCommand>();
            RegisterUiCommand<RotateGizmoModeCommand>();
            RegisterUiCommand<ScaleGizmoModeCommand>();

            RegisterUiCommand<ObjectSelectionModeCommand>();
            RegisterUiCommand<FaceSelectionModeCommand>();
            RegisterUiCommand<VertexSelectionModeCommand>();

            RegisterUiCommand<ToggleViewSelectedCommand>();
            RegisterUiCommand<ResetCameraCommand>();
            RegisterUiCommand<FocusCameraCommand>();
            RegisterUiCommand<OpenRenderSettingsWindowCommand>();

            RegisterUiCommand<DivideSubMeshCommand>();
            RegisterUiCommand<MergeObjectsCommand>();
            RegisterUiCommand<DuplicateObjectCommand>();
            RegisterUiCommand<DeleteObjectCommand>();
            RegisterUiCommand<CreateStaticMeshCommand>();

            RegisterUiCommand<ReduceMeshCommand>();
            RegisterUiCommand<OpenBmiToolCommand>();
            RegisterUiCommand<OpenMeshFitterToolCommand>();
            RegisterUiCommand<OpenReriggingToolCommand>();
            RegisterUiCommand<OpenPinToolCommand>();
            RegisterUiCommand<AssignMaterialFromOtherMeshUiCommand>();

            RegisterUiCommand<ExpandFaceSelectionCommand>();
            RegisterUiCommand<ConvertFaceToVertexCommand>();
            RegisterUiCommand<OpenVertexDebuggerCommand>();
            RegisterUiCommand<OpenPhotoStudioCommand>();
        }

        ObservableCollection<ToolbarItem> CreateToolbarMenu()
        {
            var builder = new ToolbarBuilder(_uiCommands);

            var fileToolbar = builder.CreateRootToolBar(_localizationManager.Get("KitbashTool.Menu.File"));
            builder.CreateToolBarItem<OpenModelCommand>(fileToolbar, _localizationManager.Get("KitbashTool.Menu.Open"));
            builder.CreateToolBarSeparator(fileToolbar);
            builder.CreateToolBarItem<SaveCommand>(fileToolbar, _localizationManager.Get("KitbashTool.Menu.Save"));
            builder.CreateToolBarItem<SaveAsCommand>(fileToolbar, _localizationManager.Get("KitbashTool.Menu.SaveAs"));
            builder.CreateToolBarItem<QuickExportPosedMeshCommand>(fileToolbar, _localizationManager.Get("KitbashTool.Menu.AdvancedExport"));
            builder.CreateToolBarSeparator(fileToolbar);
            builder.CreateToolBarItem<BrowseForReferenceCommand>(fileToolbar, _localizationManager.Get("KitbashTool.Menu.ImportReference"));

            var debugToolbar = builder.CreateRootToolBar(_localizationManager.Get("KitbashTool.Menu.Debug"));
            builder.CreateToolBarItem<ImportGeneralReferenceCommand>(debugToolbar, _localizationManager.Get("KitbashTool.Menu.ImportGeneral"));
            builder.CreateToolBarItem<ImportKarlHammerReferenceCommand>(debugToolbar, _localizationManager.Get("KitbashTool.Menu.ImportHammer"));

            var geometryToolbar = new ToolbarItem() { Name = _localizationManager.Get("KitbashTool.Debug.Geometry.Menu") };
            debugToolbar.Children.Add(geometryToolbar);
            builder.CreateToolBarItem<ConstructBoxUiCommand>(geometryToolbar, _localizationManager.Get("KitbashTool.Debug.Geometry.CreateBox.Menu"));
            builder.CreateToolBarItem<ConstructPlaneUiCommand>(geometryToolbar, _localizationManager.Get("KitbashTool.Debug.Geometry.CreatePlane.Menu"));
            builder.CreateToolBarItem<ConstructSphereUiCommand>(geometryToolbar, _localizationManager.Get("KitbashTool.Debug.Geometry.CreateSphere.Menu"));

            builder.CreateToolBarItem<DeleteLodsCommand>(debugToolbar, _localizationManager.Get("KitbashTool.Menu.DeleteLods"));

            var toolsToolbar = builder.CreateRootToolBar(_localizationManager.Get("KitbashTool.Menu.Tools"));
            builder.CreateToolBarItem<GroupItemsCommand>(toolsToolbar, _localizationManager.Get("KitbashTool.Menu.GroupSelection"));
            builder.CreateToolBarItem<ReduceMeshCommand>(toolsToolbar, _localizationManager.Get("KitbashTool.Menu.ReduceMesh"));
            builder.CreateToolBarItem<SortMeshesCommand>(toolsToolbar, _localizationManager.Get("KitbashTool.Menu.SortModels"));

            var renderingToolbar = builder.CreateRootToolBar(_localizationManager.Get("KitbashTool.Menu.Rendering"));
            builder.CreateToolBarItem<FocusCameraCommand>(renderingToolbar, _localizationManager.Get("KitbashTool.Menu.FocusCamera"));
            builder.CreateToolBarItem<ResetCameraCommand>(renderingToolbar, _localizationManager.Get("KitbashTool.Menu.ResetCamera"));
            builder.CreateToolBarItem<OpenRenderSettingsWindowCommand>(renderingToolbar, _localizationManager.Get("KitbashTool.Menu.OpenRenderSettings"));

            return builder.Build();
        }

        ObservableCollection<MenuBarButton> CreateButtons()
        {
            var builder = new ButtonBuilder(_uiCommands);

            // General
            builder.CreateButton<SaveCommand>(IconLibrary.SaveFileIcon);
            builder.CreateButton<BrowseForReferenceCommand>(IconLibrary.OpenReferenceMeshIcon);
            builder.CreateButton<UndoCommand>(IconLibrary.UndoIcon);
            builder.CreateButtonSeparator();

            // Object buttons
            builder.CreateButton<DivideSubMeshCommand>(IconLibrary.DivideIntoSubMeshIcon, ButtonVisibilityRule.ObjectMode);
            builder.CreateButton<MergeObjectsCommand>(IconLibrary.MergeMeshIcon, ButtonVisibilityRule.ObjectMode);
            builder.CreateButton<DuplicateObjectCommand>(IconLibrary.DuplicateIcon, ButtonVisibilityRule.ObjectMode);
            builder.CreateButton<DeleteObjectCommand>(IconLibrary.DeleteIcon, ButtonVisibilityRule.ObjectMode);
            builder.CreateButton<CreateStaticMeshCommand>(IconLibrary.FreezeAnimationIcon, ButtonVisibilityRule.ObjectMode);
            builder.CreateButtonSeparator();
            builder.CreateButton<ReduceMeshCommand>(IconLibrary.ReduceMeshIcon, ButtonVisibilityRule.ObjectMode);
            //builder.CreateButton<OpenBmiToolCommand>(ResourceController.BmiToolIcon, ButtonVisibilityRule.ObjectMode);    <-- Disabled to see if anyone complains. Plan is to delete it
            builder.CreateButton<OpenMeshFitterToolCommand>(IconLibrary.SkeletonReshaperIcon, ButtonVisibilityRule.ObjectMode);
            builder.CreateButton<OpenReriggingToolCommand>(IconLibrary.ReRiggingIcon, ButtonVisibilityRule.ObjectMode);
            builder.CreateButton<OpenPinToolCommand>(IconLibrary.PinIcon, ButtonVisibilityRule.ObjectMode);
            builder.CreateButton<AssignMaterialFromOtherMeshUiCommand>(IconLibrary.AssignTextureFromOtherIcon, ButtonVisibilityRule.ObjectMode);
            builder.CreateButton<OpenPhotoStudioCommand>(IconLibrary.CameraTool, ButtonVisibilityRule.Always);

            // Face buttons
            builder.CreateButton<ConvertFaceToVertexCommand>(IconLibrary.FaceToVertexIcon, ButtonVisibilityRule.FaceMode);
            builder.CreateButton<ExpandFaceSelectionCommand>(IconLibrary.GrowSelectionIcon, ButtonVisibilityRule.FaceMode);
            builder.CreateButton<DivideSubMeshCommand>(IconLibrary.DivideIntoSubMeshIcon, ButtonVisibilityRule.FaceMode);
            builder.CreateButton<DuplicateObjectCommand>(IconLibrary.DuplicateIcon, ButtonVisibilityRule.FaceMode);
            builder.CreateButton<DeleteObjectCommand>(IconLibrary.DeleteIcon, ButtonVisibilityRule.FaceMode);

            // Vertex buttons
            builder.CreateButton<OpenVertexDebuggerCommand>(IconLibrary.VertexDebuggerIcon, ButtonVisibilityRule.VertexMode);
            
            return builder.Build();
        }


        ObservableCollection<MenuBarButton> CreateVerticalButtons()
        {
            var builder = new ButtonBuilder(_uiCommands);

            // Gizmo buttons
            builder.CreateGroupedButton<SelectGizmoModeCommand>("Gizmo", true, IconLibrary.Gizmo_CursorIcon);
            builder.CreateGroupedButton<MoveGizmoModeCommand>("Gizmo", false, IconLibrary.Gizmo_MoveIcon);
            builder.CreateGroupedButton<RotateGizmoModeCommand>("Gizmo", false, IconLibrary.Gizmo_RotateIcon);
            builder.CreateGroupedButton<ScaleGizmoModeCommand>("Gizmo", false, IconLibrary.Gizmo_ScaleIcon);
            builder.CreateButtonSeparator();

            // Selection buttons
            builder.CreateGroupedButton<ObjectSelectionModeCommand>("SelectionMode", true, IconLibrary.Selection_Object_Icon);
            builder.CreateGroupedButton<FaceSelectionModeCommand>("SelectionMode", false, IconLibrary.Selection_Face_Icon);
            builder.CreateGroupedButton<VertexSelectionModeCommand>("SelectionMode", false, IconLibrary.Selection_Vertex_Icon);
            builder.CreateButton<ToggleViewSelectedCommand>(IconLibrary.ViewSelectedIcon);
 
            return builder.Build();
        }

        void RegisterUiCommand<T>() where T : IKitbasherUiCommand
        {
            if (_uiCommands.ContainsKey(typeof(T)))
                throw new Exception($"Ui Action of type {typeof(T)} already added");
            _uiCommands[typeof(T)] = new KitbasherMenuItem<T>(_uiCommandFactory);
        }

        void RegisterHotkeys()
        {
            var actionList = _uiCommands
                .Where(x => x.Value.Hotkey != null)
                .Select(x => x.Value);

            foreach (var item in actionList)
            {
                item.UpdateToolTip();
                _hotKeyHandler.Register(item);
            }
        }

        public bool OnKeyReleased(Key key, Key systemKey, ModifierKeys modifierKeys)
        {
            return _hotKeyHandler.TriggerCommand(key, modifierKeys);
        }

        public void OnKeyDown(Key key, Key systemKey, ModifierKeys modifiers)
        {

        }

        void OnUndoStackChanged(CommandStackChangedEvent notification)
        {
            var undoAction = GetMenuAction<UndoCommand>();

            undoAction.ToolTip = notification.HintText;
            undoAction.IsActionEnabled.Value = _commandExecutor.CanUndo();
        }

        void OnSelectionChanged(SelectionChangedEvent notification)
        {
            var state = notification.NewState;

            if (state.Mode == GeometrySelectionMode.Object)
                GetMenuAction<ObjectSelectionModeCommand>().TriggerAction();
            else if (state.Mode == GeometrySelectionMode.Face)
                GetMenuAction<FaceSelectionModeCommand>().TriggerAction();
            else if (state.Mode == GeometrySelectionMode.Vertex)
                GetMenuAction<VertexSelectionModeCommand>().TriggerAction();
            else if (state.Mode == GeometrySelectionMode.Edge)
            {
                foreach (var button in SidebarButtons.OfType<MenuBarGroupButton>().Where(button => button.GroupName == "SelectionMode"))
                    button.IsChecked.Value = false;
            }
            else
                throw new NotImplementedException("Unknown state");

            // Validate if tool button is visible
            foreach (var button in CustomButtons)
                _menuItemVisibilityRuleEngine.Validate(button);

            foreach (var button in SidebarButtons)
                _menuItemVisibilityRuleEngine.Validate(button);

            // Validate if menu action is enabled
            foreach (var action in _uiCommands.Values)
                _menuItemVisibilityRuleEngine.Validate(action);
        }

        MenuAction GetMenuAction<T>() where T : ITransientKitbasherUiCommand
        {
            return _uiCommands.First(x => x.Key == typeof(T)).Value;
        }
    }
}
