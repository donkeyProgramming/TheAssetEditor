using Editors.VfxEditor.ViewModels;
using Editors.VfxEditor.Preview;
using Editors.VfxEditor.Views;
using Editors.VfxEditor.Vocabulary;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.VfxEditor.VfxEditorPlugin))]

namespace Editors.VfxEditor
{
    public class VfxEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId VfxEditor = new("Vfx_Editor");

        public override PluginInfo Info => new("vfx-editor", "VFX Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<VfxEditorView>();
            serviceCollection.AddScoped<VfxEditorViewModel>();
            serviceCollection.AddScoped<IEditorInterface, VfxEditorViewModel>();
            serviceCollection.AddSingleton<VfxVocabularyService>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            // vfx\*.xml only; every other .xml keeps the text editor. Both match a vfx file, so the AssetEditor asks which to use.
            registrar
                .AddEditor<VfxEditorViewModel, VfxEditorView>(VfxEditor, "VFX Editor")
                .AddToToolsMenu(ToolsMenuSection.Misc)
                .AddGameComponent<VfxPreviewComponent>()
                .AddExtension(".xml", EditorPriority.High)
                .ValidForFoldersContaining("vfx\\");
        }
    }
}
