using Editors.MusicDatEditor.ViewModels;
using Editors.MusicDatEditor.Views;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

[assembly: AssetEditorPlugin(typeof(Editors.MusicDatEditor.MusicDatEditorPlugin))]

namespace Editors.MusicDatEditor
{
    public class MusicDatEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId MusicDatEditor = new("MusicDat_Editor");

        public override PluginInfo Info => new("music-script-viewer", "Music Script Viewer");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<MusicDatEditorView>();
            serviceCollection.AddTransient<MusicDatEditorViewModel>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            // "campaign_music.dat" / "battle_music.dat" have only one dot, so the generic
            // extension match resolves to plain ".dat" - scope it to just these two known file
            // names, the same way DatLoader.cs excludes them by exact name from its own
            // (unrelated) sound-bank .dat loader.
            registrar
                .AddEditor<MusicDatEditorViewModel, MusicDatEditorView>(MusicDatEditor, "Music Script Viewer")
                .AddExtension(".dat", EditorPriority.High)
                .ValidForFoldersContaining("campaign_music.dat")
                .ValidForFoldersContaining("battle_music.dat")
                .AddToToolsMenu(ToolsMenuSection.Audio);
        }
    }
}
