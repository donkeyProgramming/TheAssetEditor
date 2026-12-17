using Editors.Shared.Core.Common.BaseControl;
using GameWorld.Core.Components;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(FolderTestPlugin.FolderTestPlugin))]

namespace FolderTestPlugin
{
    // Two editors: a plain one, and a 3D one with a component of its own, so the tests can see that both kinds open
    // from a plugin loaded out of a folder
    public class FolderTestPlugin : AssetEditorPlugin
    {
        public static readonly EditorId TextEditor = new("FolderTest_Editor");
        public static readonly EditorId SceneEditor = new("FolderTest_Scene_Editor");

        public override PluginInfo Info => new("folder-test", "Folder Test Plugin");

        public override void Register(IPluginRegistrar registrar)
        {
            registrar.AddEditor<FolderTestViewModel, FolderTestView>(TextEditor, "Folder Test Editor");
            registrar
                .AddEditor<FolderTestSceneViewModel, EditorHostView>(SceneEditor, "Folder Test 3D Editor")
                .AddGameComponent<FolderTestComponent>();
        }
    }

    public class FolderTestViewModel : IEditorInterface
    {
        public string DisplayName { get; set; } = "Folder Test Editor";
        public void Close() { }
    }

    public class FolderTestView : System.Windows.Controls.UserControl { }

    public class FolderTestSceneViewModel(IEditorHostParameters editorHostParameters) : EditorHostBase(editorHostParameters)
    {
        public override Type EditorViewModelType => typeof(FolderTestView);
    }

    public class FolderTestComponent : BaseComponent { }
}
