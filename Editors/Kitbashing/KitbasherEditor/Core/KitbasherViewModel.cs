using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Editors.KitbasherEditor.ChildEditors.SaveDialog;
using Editors.KitbasherEditor.Core.Animation;
using Editors.KitbasherEditor.Core.MenuBarViews;
using Editors.KitbasherEditor.Core.SceneExplorer;
using Editors.KitbasherEditor.Core.SceneNodeEditor;
using Editors.KitbasherEditor.Events.Handlers;
using Editors.KitbasherEditor.Interactions;
using Editors.KitbasherEditor.Services;
using Editors.KitbasherEditor.UiCommands;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.WpfWindow;
using Shared.Core.Editors;
using Shared.Core.ErrorHandling;
using Shared.Core.Events;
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
        private readonly ILogger _logger;
        private readonly KitbashViewDropHandler _dropHandler;
        private readonly KitbashSceneCreator _kitbashSceneCreator;
        private readonly FocusSelectableObjectService _focusSelectableObjectComponent;
        private readonly SkeletonChangedHandler _skeletonChangedHandler;
        private readonly IEventHub _eventHub;
        private readonly CommandManager _commandManager;

        private readonly KitbashInteractionHost _interactionHost;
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

        PackFile _inputFileReference;
        public PackFile CurrentFile { get => _inputFileReference; }

        private bool _hasUnsavedChanges;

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
            CommandManager commandManager)
        {
            _commandManager = commandManager;
            _uiCommandFactory = uiCommandFactory;
            _interactionHost = interactionHost;
            _interactionHost.WidgetChanged += ViewportWidgetChanged;
            _interactionHost.StatusChanged += ViewportStatusChanged;
            _logger = scopedLogger.ForContext<KitbasherViewModel>();

            _dropHandler = dropHandler;
            _kitbashSceneCreator = kitbashSceneCreator;
            _focusSelectableObjectComponent = focusSelectableObjectComponent;
            _skeletonChangedHandler = skeletonChangedHandler;
            _eventHub = eventHub;
            Scene = gameWorld;
            Animation = animationControllerViewModel;
            SceneExplorer = sceneExplorerViewModel;
            MenuBar = menuBarViewModel;
            MenuBar.InteractionHost = interactionHost;
            SceneNodeEditor = sceneNodeEditorView;
            
            // Events
            eventHub.Register<ScopedFileSavedEvent>(this, OnFileSaved);
            eventHub.Register<CommandStackChangedEvent>(this, OnCommandStackChanged);
            eventHub.Register<CommandStackUndoEvent>(this, OnCommandUndone);
            eventHub.Register<UiCommands.KitbashOpenModelRequestedEvent>(this, OnOpenModelRequested);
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
                _inputFileReference = fileToLoad;
                _kitbashSceneCreator.CreateFromPackFile(fileToLoad);
                var shouldFocusScene = string.Equals(Path.GetExtension(fileToLoad.Name), ".variantmeshdefinition", StringComparison.InvariantCultureIgnoreCase) == false;
                if (shouldFocusScene)
                    _focusSelectableObjectComponent.FocusScene();
                DisplayName = fileToLoad.Name;
            }
            catch (Exception e)
            {
                _logger.Here().Error($"Unable to load file '{fileToLoad?.Name}' \n {e.Message}");
                throw new Exception($"Unable to load file '{fileToLoad?.Name}", e);
            }
        }

        readonly IUiCommandFactory _uiCommandFactory;

        // File > Open: a tab opened from the Editors menu has no model yet and loads it; one that has opens it in a new tab
        void OnOpenModelRequested(UiCommands.KitbashOpenModelRequestedEvent request)
        {
            if (_inputFileReference == null)
                LoadFile(request.File);
            else
                _uiCommandFactory.Create<global::Shared.Core.Commands.OpenEditorCommand>().Execute(request.File, KitbasherPlugin.KitbashEditor);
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
            HasUnsavedChanges = false;
            DisplayName = Path.GetFileName(notification.NewPath);
        }

        void OnCommandStackChanged(CommandStackChangedEvent notification)
        {
            if (notification.IsMutation)
                HasUnsavedChanges = true;
        }

        // The undone change may already be in the saved file
        void OnCommandUndone(CommandStackUndoEvent notification)
        {
            if (notification.IsMutation)
                HasUnsavedChanges = true;
        }
    }
}
