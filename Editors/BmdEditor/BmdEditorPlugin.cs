using Editors.BmdEditor.ContextMenu;
using Editors.BmdEditor.Elements;
using Editors.BmdEditor.Services;
using Editors.BmdEditor.ViewModels;
using Editors.BmdEditor.Views;
using GameWorld.Core.Components.Selection;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Editors;
using Shared.Core.Plugins;
using Shared.GameFormats.Bmd;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;

[assembly: AssetEditorPlugin(typeof(Editors.BmdEditor.BmdEditorPlugin))]

namespace Editors.BmdEditor
{
    public class BmdEditorPlugin : AssetEditorPlugin
    {
        public static readonly EditorId BmdEditor = new("BMD_Editor");

        public override PluginInfo Info => new("bmd-editor", "BMD Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<BmdEditorView>();

            serviceCollection.AddScoped<BmdEditorViewModel>();

            serviceCollection.AddScoped<BmdSceneCreator>();
            serviceCollection.AddScoped<BmdPropMeshCache>();
            serviceCollection.AddScoped<SelectionManager>();
            serviceCollection.AddScoped<BmdElementLoader>();

            serviceCollection.AddScoped<ExportBmdAsTerryProjectCommand>();
            serviceCollection.AddSingleton<IPackFileContextMenuRegistration, BmdPackFileContextMenuRegistration>();

            RegisterAllAsInterface<IDeveloperConfiguration>(serviceCollection, ServiceLifetime.Transient);
        }

        public override void Register(IPluginRegistrar registrar)
        {
            // Folder rules are path-substring checks that apply to every extension below, so ".bmd" keeps
            // prefabs and the name parts keep only the battle-map BMDs among .bin files (see BmdFileNames).
            var builder = registrar
                .AddEditor<BmdEditorViewModel, BmdEditorView>(BmdEditor, "BMD Editor")
                .AddExtension(BmdFileNames.BmdExtension, EditorPriority.Default)
                .AddExtension(BmdFileNames.BinExtension, EditorPriority.Default)
                .AddToEditorsMenu(EditorsMenuSection.Misc)
                .AddGameComponent<BmdGizmoComponent>()
                .ValidForFoldersContaining(BmdFileNames.BmdExtension);
            foreach (var namePart in BmdFileNames.BinNameParts)
                builder.ValidForFoldersContaining(namePart);
        }
    }

    public class BmdPackFileContextMenuRegistration : IPackFileContextMenuRegistration
    {
        public void Register(PackFileContextMenuRegistry registry)
        {
            registry.RegisterPackFileContextMenuItem<ExportBmdAsTerryProjectCommand>(ContextMenuType.MainApplication, path: "Export", priority: 40, ContextMenuCluster.Export);
        }
    }
}
