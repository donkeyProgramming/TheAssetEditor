using Editors.HelloEditor.Panel;
using Editors.HelloEditor.SceneEditor;
using Editors.HelloEditor.TextEditor;
using Editors.Shared.Core.Common.BaseControl;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Editors;
using Shared.Core.Plugins;
using Shared.Ui.BaseDialogs.PackFileTree;

// Names the plugin class. The host looks for this attribute on every assembly in its plugin list.
[assembly: AssetEditorPlugin(typeof(Editors.HelloEditor.HelloPlugin))]

namespace Editors.HelloEditor
{
    public class HelloPlugin : AssetEditorPlugin
    {
        // Editor ids are stable strings: the Editors menu and the "which editor?" dialog name each editor by the
        // MenuBar.Editors.<id> language key
        public static readonly EditorId HelloTextEditor = new("Hello_Editor");
        public static readonly EditorId HelloSceneEditor = new("Hello_Scene_Editor");

        // A new Editors menu section, titled by MenuBar.Editors.Section.Hello, and a new menu, titled by MenuBar.Hello
        public const string EditorsSection = "Hello";
        public const string Menu = "Hello";

        // A side panel's id is stored in the user's settings when they hide it, so like a plugin id it never changes
        public const string Panel = "hello-panel";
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
            // A file editor: opens .hello files from the pack tree, and an empty tab from the Editors menu
            registrar
                .AddEditor<HelloTextViewModel, HelloTextView>(HelloTextEditor, "Hello Editor")
                .AddExtension(".hello", EditorPriority.Default)
                .AddToEditorsMenu(EditorsSection);

            // A 3D editor: EditorHostView shows the 3D view, and beside it the panel HelloSceneViewModel names.
            // HelloCubeComponent goes into this editor's 3D view only.
            registrar
                .AddEditor<HelloSceneViewModel, EditorHostView>(HelloSceneEditor, "Hello 3D Editor")
                .AddToEditorsMenu(EditorsSection)
                .AddGameComponent<HelloCubeComponent>();

            // Ctrl+Shift+H runs it from anywhere in the main window, unless the focused control uses the key itself
            registrar.AddMenuItem<HelloGreetingCommand>(Menu, "MenuBar.Hello.Greet", shortcut: "Ctrl+Shift+H");
            // A side panel below the pack tree, with a checkbox in the View menu. AddPanel registers the view model as
            // scoped; the host resolves it in the main window's scope, so there's one.
            registrar.AddPanel<HelloPanelViewModel, HelloPanelView>(Panel, "Hello.Panel.Title");
            // Long work behind AE's progress window, through ILongRunningTaskRunner
            registrar.AddMenuItem<HelloCountFilesCommand>(Menu, "MenuBar.Hello.CountFiles");
            // Settings, with a page in Settings > Plugin settings to change them
            registrar.AddSettings<HelloSettings, HelloSettingsView>();
            registrar.AddStartupTask<HelloStartupTask>();

            // The pack tree shows .hello files with this icon, built into this DLL as a Resource (see the csproj)
            registrar.AddFileIcon(".hello", "Icons/hello.png");

            // The pack tree's Create menu, on folders that can be edited, gets "Hello file", which makes a .hello file
            registrar.AddNewFileTemplate(NewFileLanguageKey, ".hello", () => System.Text.Encoding.UTF8.GetBytes("Hello!"), defaultName: "greeting");
        }
    }
}
