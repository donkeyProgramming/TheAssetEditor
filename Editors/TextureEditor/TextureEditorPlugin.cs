using Editors.TextureEditor.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using TextureEditor.Views;

[assembly: AssetEditorPlugin(typeof(Editors.TextureEditor.TextureEditorPlugin))]

namespace Editors.TextureEditor
{
    public class TextureEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId TextureEditor = new("Texture_Editor");

        public override PluginInfo Info => new("texture-viewer", "Texture Viewer");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<TexturePreviewView>();
            serviceCollection.AddTransient<TextureEditorViewModel>();
            serviceCollection.AddTransient<TextureBuilder>();  
            serviceCollection.AddTransient<IEditorInterface, TextureEditorViewModel>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<TextureEditorViewModel, TexturePreviewView>(TextureEditor, "Texture Viewer")
                .AddToToolsMenu(ToolsMenuSection.Misc)
                .AddExtension(".dds", EditorPriority.Default)
                .AddExtension(".png", EditorPriority.Default)
                .AddExtension(".jpeg", EditorPriority.Default);
        }
    }
}
