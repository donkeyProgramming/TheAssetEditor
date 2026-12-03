using CommunityToolkit.Mvvm.ComponentModel;
using Editors.Shared.Core.Common.BaseControl;
using Shared.Core.Services;
using Shared.Core.ToolCreation;

namespace Editors.HelloEditor.SceneEditor
{
    /// <summary>A 3D editor. EditorHostBase gives it the 3D view, camera, scene object list and animation player, and
    /// adds the 3D components (the shared ones, plus this editor's HelloCubeComponent) to its view.</summary>
    public partial class HelloSceneViewModel : EditorHostBase
    {
        readonly HelloCubeComponent _cube;

        [ObservableProperty] float _cubeSize;

        // The panel EditorHostView shows beside the 3D view
        public override Type EditorViewModelType => typeof(HelloSceneView);

        // The component is scoped, so this is the same one the 3D view draws
        public HelloSceneViewModel(IEditorHostParameters editorHostParameters, HelloCubeComponent cube, HelloSettings settings, LocalizationManager localization)
            : base(editorHostParameters)
        {
            _cube = cube;
            DisplayName = localization.Get(EditorNames.LanguageKey(HelloPlugin.HelloSceneEditor));
            CubeSize = settings.CubeSize;
        }

        partial void OnCubeSizeChanged(float value) => _cube.Size = value;
    }
}
