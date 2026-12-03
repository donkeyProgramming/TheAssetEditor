using Editors.CscEditor.Services;
using Editors.CscEditor.ViewModels;
using Editors.CscEditor.Views;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.CscEditor.CscEditorPlugin))]

namespace Editors.CscEditor
{
    public class CscEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId CscEditor = new("Csc_Editor");

        public override PluginInfo Info => new("csc-editor", "Composite Scene Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            // Views
            serviceCollection.AddTransient<CscEditorView>();

            // ViewModels
            serviceCollection.AddScoped<CscEditorViewModel>();
            serviceCollection.AddScoped<IEditorInterface, CscEditorViewModel>();

            // Services
            serviceCollection.AddScoped<CscPlaybackContext>();
            serviceCollection.AddScoped<CscSceneGraphBuilder>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<CscEditorViewModel, CscEditorView>(CscEditor, "Composite Scene Editor")
                .AddExtension(".csc", EditorPriority.Default)
                .AddToToolsMenu(ToolsMenuSection.Misc)
                .AddGameComponent<CscAnimationComponent>()
                .AddGameComponent<CscGizmoComponent>();
        }
    }
}
