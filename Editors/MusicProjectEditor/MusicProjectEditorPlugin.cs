using Editors.Audio.Shared.AudioProject;
using Editors.MusicProjectEditor.ViewModels;
using Editors.MusicProjectEditor.Views;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.MusicProjectEditor.MusicProjectEditorPlugin))]

namespace Editors.MusicProjectEditor
{
    public class MusicProjectEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId MusicProjectEditor = new("MusicProject_Editor");

        public override PluginInfo Info => new("music-project-editor", "Music Project Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<MusicProjectEditorView>();
            serviceCollection.AddTransient<MusicProjectEditorViewModel>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<MusicProjectEditorViewModel, MusicProjectEditorView>(MusicProjectEditor, "Music Project Editor")
                .AddExtension(MusicAudioProjectService.FileExtension, EditorPriority.High)
                .AddToToolsMenu(ToolsMenuSection.Audio);
        }
    }
}
