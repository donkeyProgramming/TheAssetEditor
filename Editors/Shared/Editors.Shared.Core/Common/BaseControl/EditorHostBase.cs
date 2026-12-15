using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Editors.Shared.Core.Common.AnimationPlayer;
using Editors.Shared.Core.Common.ReferenceModel;
using GameWorld.Core.Components.Navigation;
using GameWorld.Core.WpfWindow;
using Shared.Core.ToolCreation;

namespace Editors.Shared.Core.Common.BaseControl
{
    public abstract partial class EditorHostBase : ObservableObject, IEditorInterface, IEditorViewModelTypeProvider
    {
        private readonly FocusSelectableObjectService _focusSelectableObjectService;
        protected readonly SceneObjectViewModelBuilder _sceneObjectViewModelBuilder;
        protected readonly SceneObjectEditor _sceneObjectEditor;

        protected FocusSelectableObjectService FocusService => _focusSelectableObjectService;
        protected SceneObjectEditor SceneObjectEditor => _sceneObjectEditor;

        public abstract Type EditorViewModelType { get; }

        [ObservableProperty] string _displayName = "Not set";
        [ObservableProperty] IWpfGame? _gameWorld;
        [ObservableProperty] ObservableCollection<SceneObjectViewModel> _sceneObjects = new();
        [ObservableProperty] AnimationPlayerViewModel _player;
        [ObservableProperty] GridLength _leftColumnWidth = new(0.75, GridUnitType.Star);
        [ObservableProperty] GridLength _rightColumnWidth = new(0.25, GridUnitType.Star);

        public EditorHostBase(IEditorHostParameters inputParams)
        {
            GameWorld = inputParams.GameWorld;
            Player = inputParams.AnimationPlayerViewModel;

            _focusSelectableObjectService = inputParams.FocusSelectableObjectService;
            _sceneObjectViewModelBuilder = inputParams.SceneObjectViewModelBuilder;
            _sceneObjectEditor = inputParams.SceneObjectEditor;

            if (this is IUndoRedoEditor editor)
            {
                UndoCommand = new RelayCommand(editor.Undo, () => editor.CanUndo);
                RedoCommand = new RelayCommand(editor.Redo, () => editor.CanRedo);
            }

            inputParams.ComponentInserter.Execute();
        }

        // Ctrl+Z, and Ctrl+Y or Ctrl+Shift+Z, anywhere in the editor (the 3D view included); null unless it is an IUndoRedoEditor
        public ICommand? UndoCommand { get; }
        public ICommand? RedoCommand { get; }

        [RelayCommand] void ResetCamera() => _focusSelectableObjectService.ResetCamera();
        [RelayCommand] void FocusCamera() => _focusSelectableObjectService.FocusSelection();

        public virtual void Close()
        {
            GameWorld = null;
        }

        public SceneObjectViewModel? GetSceneObjectFromId(string id)
        {
            var view = SceneObjects.FirstOrDefault(x => x.Data.Id == id);
            return view;
        }
    }
}
