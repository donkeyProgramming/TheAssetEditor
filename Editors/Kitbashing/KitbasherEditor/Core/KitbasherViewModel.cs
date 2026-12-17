using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.ChildEditors.SaveDialog;
using Editors.KitbasherEditor.Core.Animation;
using Editors.KitbasherEditor.Core.MenuBarViews;
using Editors.KitbasherEditor.Core.SceneExplorer;
using Editors.KitbasherEditor.Core.SceneNodeEditor;
using Editors.KitbasherEditor.Events;
using Editors.KitbasherEditor.Events.Handlers;
using Editors.KitbasherEditor.Interactions;
using Editors.KitbasherEditor.Services;
using Editors.KitbasherEditor.Services.SceneSaving;
using Editors.KitbasherEditor.Services.SceneSaving.Geometry;
using Editors.KitbasherEditor.Services.SceneSaving.Material;
using Editors.KitbasherEditor.UiCommands;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.SceneNodes;
using GameWorld.Core.WpfWindow;
using Shared.Core.Commands;
using Shared.Core.Editors;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Ui.Common;

namespace Editors.KitbasherEditor.Core
{
    public partial class KitbasherViewModel : ObservableObject, 
        IFileEditor,
        ISaveAsEditor,
        IUndoRedoEditor,
        IDropTarget<PackFile>,
        IAcceptsImportedFile
    {
        private readonly IEventHub _eventHub;
        private readonly ILogger _logger;
        private readonly KitbashViewDropHandler _dropHandler;
        private readonly KitbashSceneCreator _kitbashSceneCreator;
        private readonly FocusSelectableObjectService _focusSelectableObjectComponent;
        private readonly SkeletonChangedHandler _skeletonChangedHandler;
        private readonly IUiCommandFactory _uiCommandFactory;
        private readonly KitbashInteractionHost _interactionHost;
        private readonly CommandManager _commandManager;
        private readonly IPackFileService _packFileService;
        private readonly GeometrySaveSettings _saveSettings;

        public FrameworkElement? ViewportWidget => _interactionHost.ViewportWidget;
        public string? ViewportStatusText => _interactionHost.ViewportStatusText;

        public IWpfGame Scene { get; set; }
        public SceneExplorerViewModel SceneExplorer { get; set; }
        public SceneNodeEditorViewModel SceneNodeEditor { get; set; }
        public MenuBarViewModel MenuBar { get; set; }
        public AnimationControllerViewModel Animation { get; set; }

        [ObservableProperty] string _displayName = "Kitbash Tool";
        [ObservableProperty] GridLength _leftColumnWidth = new(0.75, GridUnitType.Star);
        [ObservableProperty] GridLength _rightColumnWidth = new(0.25, GridUnitType.Star);

        public PackFile CurrentFile { get; private set; }

        private bool _hasUnsavedChanges;

        // The last change on the undo stack when the model was saved, and what has changed since that the stack doesn't hold
        private IAeUndoCommandCommand? _savedMutation;
        private bool _hasUnsavedNodeEdits;
        private readonly HashSet<ISceneNode> _nodesWithChangedVisibility = [];

        public KitbasherViewModel(
            IEventHub eventHub,
            IScopedLogger scopedLogger,
            IWpfGame gameWorld,
            MenuBarViewModel menuBarViewModel,
            AnimationControllerViewModel animationControllerViewModel,
            SceneExplorerViewModel sceneExplorerViewModel,
            KitbashViewDropHandler dropHandler,
            KitbashSceneCreator kitbashSceneCreator,
            FocusSelectableObjectService focusSelectableObjectComponent,
            IComponentInserter componentInserter,
            SkeletonChangedHandler skeletonChangedHandler,
            SceneNodeEditorViewModel sceneNodeEditorView,
            IUiCommandFactory uiCommandFactory,
            KitbashInteractionHost interactionHost,
            CommandManager commandManager,
            IPackFileService packFileService,
            GeometrySaveSettings saveSettings)
        {
            _eventHub = eventHub;
            _logger = scopedLogger.ForContext<KitbasherViewModel>();
            Scene = gameWorld;
            MenuBar = menuBarViewModel;
            Animation = animationControllerViewModel;
            SceneExplorer = sceneExplorerViewModel;
            _dropHandler = dropHandler;
            _kitbashSceneCreator = kitbashSceneCreator;
            _focusSelectableObjectComponent = focusSelectableObjectComponent;
            _skeletonChangedHandler = skeletonChangedHandler;
            SceneNodeEditor = sceneNodeEditorView;
            _uiCommandFactory = uiCommandFactory;
            _interactionHost = interactionHost;
            _commandManager = commandManager;
            _packFileService = packFileService;
            _saveSettings = saveSettings;

            MenuBar.InteractionHost = interactionHost;
            _interactionHost.WidgetChanged += ViewportWidgetChanged;
            _interactionHost.StatusChanged += ViewportStatusChanged;
            
            // Events
            eventHub.Register<ScopedFileSavedEvent>(this, OnFileSaved);
            eventHub.Register<CommandStackChangedEvent>(this, _ => UpdateHasUnsavedChanges());
            eventHub.Register<CommandStackUndoEvent>(this, _ => UpdateHasUnsavedChanges());
            eventHub.Register<KitbashOpenModelRequestedEvent>(this, OnOpenModelRequested);
            eventHub.Register<SceneNodeEditedEvent>(this, OnSceneNodeEdited);
            eventHub.Register<SceneObjectVisibilityChangedEvent>(this, OnVisibilityChanged);
            eventHub.Register<PackFileContainerFileRenamedEvent>(this, _ => FollowOpenFile());
            eventHub.Register<PackFileContainerFolderRenamedEvent>(this, _ => FollowOpenFile());
            eventHub.Register<PackFileContainerFilesAddedEvent>(this, OnFilesAdded);
            skeletonChangedHandler.Subscribe(eventHub);
            
            // Ensure all game components are added to the editor
            componentInserter.Execute();

            // A tab opened from the Editors menu has no model, but its commands still need the scene's standard nodes
            _kitbashSceneCreator.EnsureSceneNodes();
        }

        public void LoadFile(PackFile fileToLoad)
        {
            try
            {
                _kitbashSceneCreator.CreateFromPackFile(fileToLoad);
                var shouldFocusScene = string.Equals(Path.GetExtension(fileToLoad.Name), ".variantmeshdefinition", StringComparison.InvariantCultureIgnoreCase) == false;
                if (shouldFocusScene)
                    _focusSelectableObjectComponent.FocusScene();
                _nodesWithChangedVisibility.Clear();
                CurrentFile = fileToLoad;
                DisplayName = fileToLoad.Name;
            }
            catch (Exception e)
            {
                _logger.Here().Error($"Unable to load file '{fileToLoad?.Name}' \n {e.Message}");
                throw new Exception($"Unable to load file '{fileToLoad?.Name}", e);
            }
        }

        // File > Open: a tab with nothing to save yet loads the model; any other opens it in a new tab
        void OnOpenModelRequested(KitbashOpenModelRequestedEvent request)
        {
            if (CanSaveAs == false)
                LoadFile(request.File);
            else
                _uiCommandFactory.Create<OpenEditorCommand>().Execute(request.File, KitbasherPlugin.KitbashEditor);
        }

        public void Close()
        {
            _eventHub.UnRegister(this);
            _skeletonChangedHandler.Unsubscribe();
            _interactionHost.WidgetChanged -= ViewportWidgetChanged;
            _interactionHost.StatusChanged -= ViewportStatusChanged;
        }

        private void ViewportWidgetChanged() => OnPropertyChanged(nameof(ViewportWidget));
        private void ViewportStatusChanged() => OnPropertyChanged(nameof(ViewportStatusText));

        public bool HasUnsavedChanges
        {
            get => _hasUnsavedChanges;
            set
            {
                _hasUnsavedChanges = value;
                OnPropertyChanged(nameof(HasUnsavedChanges));
            }
        }

        public bool Save() => _uiCommandFactory.Create<SaveCommand>().ExecuteWithResult()?.Status == true;

        public bool CanSaveAs => CurrentFile != null || HasUnsavedChanges;

        public bool SaveAs() => _uiCommandFactory.Create<SaveAsCommand>().ExecuteWithResult()?.Status == true;

        public bool CanUndo => _commandManager.CanUndo();
        public bool CanRedo => _commandManager.CanRedo;

        public void Undo() => _commandManager.Undo();
        public void Redo() => _commandManager.TryRedo();

        public bool CanImport(PackFile file)
        {
            return string.Equals(file.Extension, ".rigid_model_v2", StringComparison.InvariantCultureIgnoreCase)
                || string.Equals(file.Extension, ".wsmodel", StringComparison.InvariantCultureIgnoreCase)
                || string.Equals(file.Extension, ".variantmeshdefinition", StringComparison.InvariantCultureIgnoreCase);
        }

        public void Import(PackFile file) => _uiCommandFactory.Create<ImportReferenceMeshCommand>(x => x.Configure(file)).Execute();

        public bool AllowDrop(PackFile node, PackFile targeNode = null) => _dropHandler.AllowDrop(node, targeNode);
        public bool Drop(PackFile node, PackFile targeNode = null) => _dropHandler.Drop(node);

        void OnFileSaved(ScopedFileSavedEvent notification)
        {
            _savedMutation = _commandManager.LatestMutation;
            _hasUnsavedNodeEdits = false;
            _nodesWithChangedVisibility.Clear();
            HasUnsavedChanges = false;

            var savedFile = FindSavedFile(notification.NewPath);
            if (savedFile == null)
                return;

            CurrentFile = savedFile;
            DisplayName = savedFile.Name;
        }

        PackFile? FindSavedFile(string meshPath)
        {
            var editablePack = _packFileService.GetEditablePack();
            PackFile? mesh = null;
            if (_saveSettings.GeometryOutputType != GeometryStrategy.None)
                mesh = _packFileService.FindFile(meshPath, editablePack);

            PackFile? wsModel = null;
            if (_saveSettings.MaterialOutputType != MaterialStrategy.None)
                wsModel = _packFileService.FindFile(Path.ChangeExtension(meshPath, ".wsmodel"), editablePack);

            if (string.Equals(CurrentFile?.Extension, ".wsmodel", StringComparison.InvariantCultureIgnoreCase))
                return wsModel ?? mesh;

            return mesh ?? wsModel;
        }

        // A moved file comes back as an added one
        void OnFilesAdded(PackFileContainerFilesAddedEvent notification)
        {
            if (notification.AddedFiles.Contains(CurrentFile))
                FollowOpenFile();
        }

        void FollowOpenFile()
        {
            if (CurrentFile == null)
                return;

            var path = _packFileService.TryGetFullPath(CurrentFile);
            if (path != null)
                _saveSettings.SaveBeside(path);
        }

        void OnSceneNodeEdited(SceneNodeEditedEvent notification)
        {
            // References aren't saved
            if (SceneNodeHelper.IsPartOfEditableModel(notification.Node) == false)
                return;

            _hasUnsavedNodeEdits = true;
            UpdateHasUnsavedChanges();
        }

        // A save leaves out hidden meshes and groups. Showing one of the model's LODs only changes the view.
        void OnVisibilityChanged(SceneObjectVisibilityChangedEvent notification)
        {
            if (notification.Node is Rmv2LodNode or Rmv2ModelNode || notification.Node is not (Rmv2MeshNode or GroupNode))
                return;

            if (_nodesWithChangedVisibility.Remove(notification.Node) == false)
                _nodesWithChangedVisibility.Add(notification.Node);
            UpdateHasUnsavedChanges();
        }

        void UpdateHasUnsavedChanges()
        {
            HasUnsavedChanges = _hasUnsavedNodeEdits
                || _commandManager.LatestMutation != _savedMutation
                || _nodesWithChangedVisibility.Any(IsInEditableModel);
        }

        static bool IsInEditableModel(ISceneNode node) => SceneNodeHelper.IsPartOfEditableModel(node) && node.Parent.Children.Contains(node);
    }
}
