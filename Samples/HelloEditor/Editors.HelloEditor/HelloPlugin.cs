using Editors.HelloEditor.SceneEditor;
using Editors.HelloEditor.TextEditor;
using Editors.Shared.Core.Common.BaseControl;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Shared.Ui.BaseDialogs.PackFileTree;

// Names the plugin class. The host looks for this attribute on every assembly in its plugin list.
[assembly: AssetEditorPlugin(typeof(Editors.HelloEditor.HelloPlugin))]

namespace Editors.HelloEditor
{
    public class HelloPlugin : AssetEditorPlugin
    {
        // Editor ids are stable strings: the Tools menu and the "which editor?" dialog name each editor by the
        // MenuBar.Tools.<id> language key
        public static readonly EditorId HelloTextEditor = new("Hello_Editor");
        public static readonly EditorId HelloSceneEditor = new("Hello_Scene_Editor");

        // A new Tools menu section, titled by MenuBar.Tools.Section.Hello, and a new menu, titled by MenuBar.Hello
        public const string ToolsSection = "Hello";
        public const string Menu = "Hello";

        public const string NewFileLanguageKey = "Hello.NewFile";

        public override PluginInfo Info => new("hello", "Hello Editor");

        // Services the plugin's editors and commands need. AddEditor registers each editor's view model as scoped (one
        // per editor tab), AddGameComponent its component and AddMenuItem its command, so only other services go here.
        public override void ConfigureServices(IServiceCollection services)
        {
            // The pack tree's tooltip for .hello files
            services.AddTransient<IPackFileTooltipProvider, HelloTooltipProvider>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            // A file editor: opens .hello files from the pack tree, and an empty tab from the Tools menu
            registrar
                .AddEditor<HelloTextViewModel, HelloTextView>(HelloTextEditor, "Hello Editor")
                .AddExtension(".hello", EditorPriority.Default)
                .AddToToolsMenu(ToolsSection);

            // A 3D editor: EditorHostView shows the 3D view, and beside it the panel HelloSceneViewModel names.
            // HelloCubeComponent goes into this editor's 3D view only.
            registrar
                .AddEditor<HelloSceneViewModel, EditorHostView>(HelloSceneEditor, "Hello 3D Editor")
                .AddToToolsMenu(ToolsSection)
                .AddGameComponent<HelloCubeComponent>();

            registrar.AddMenuItem<HelloGreetingCommand>(Menu, "MenuBar.Hello.Greet");
            registrar.AddSettings<HelloSettings>();
            registrar.AddStartupTask<HelloStartupTask>();

            // The pack tree shows .hello files with this icon, built into this DLL as a Resource (see the csproj)
            registrar.AddFileIcon(".hello", "Icons/hello.png");

            // The pack tree's Create menu, on folders that can be edited, gets "Hello file", which makes a .hello file
            registrar.AddNewFileTemplate(NewFileLanguageKey, ".hello", () => System.Text.Encoding.UTF8.GetBytes("Hello!"), defaultName: "greeting");
        }
    }
}
