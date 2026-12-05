using AnimationEditor.Common.BaseControl;
using CommonControls.Editors.BoneMapping.View;
using CommonControls.Editors.TextEditor;
using Editors.Shared.Core.Common;
using Editors.Shared.Core.Common.AnimationPlayer;
using Editors.Shared.Core.Common.BaseControl;
using Editors.Shared.Core.Editors.VariantMeshDefinition;
using Editors.Shared.Core.ImportExport;
using Editors.Shared.Core.ImportExport.Exporting;
using Editors.Shared.Core.ImportExport.Importing;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;
using Shared.Ui.BaseDialogs.PackFileTree.ContextMenu;
using Shared.Ui.Editors.BoneMapping;
using Shared.Ui.Editors.TextEditor;

[assembly: AssetEditorPlugin(typeof(Editors.Shared.Core.SharedEditorsPlugin))]

namespace Editors.Shared.Core
{
    public class SharedEditorsPlugin : AssetEditorPlugin
    {
        public static readonly EditorId VariantMeshTextEditor = new("XML_VariantMesh_Editor");
        public static readonly EditorId TextEditor = new("XML_Editor");

        public override PluginInfo Info => new("shared-editors", "Shared editor services and Text Editor");

        public override void ConfigureServices(IServiceCollection serviceCollection)
        {
            serviceCollection.AddTransient<VariantMeshToXmlConverter>();
            serviceCollection.AddTransient<TextEditorViewModel<VariantMeshToXmlConverter>>();

            serviceCollection.AddTransient<TextEditorView>();
            serviceCollection.AddTransient<DefaultTextConverter>();
            serviceCollection.AddTransient<TextEditorViewModel<DefaultTextConverter>>();


            serviceCollection.AddScoped<BoneMappingView>();
            serviceCollection.AddScoped<BoneMappingViewModel>();


            serviceCollection.AddScoped<SceneObjectEditor>();
            serviceCollection.AddScoped<AnimationPlayerViewModel>();
            serviceCollection.AddScoped<SceneObjectViewModelBuilder>();
            serviceCollection.AddScoped<EditorHostView>();

            serviceCollection.AddScoped<IEditorHostParameters, EditorHostParameters>();

            // The Export and Import windows. Plugins add the formats, as IExporterViewModel and IImporterViewModel.
            RegisterWindow<ExportWindow>(serviceCollection);
            serviceCollection.AddTransient<ExporterCoreViewModel>();
            serviceCollection.AddTransient<IExportFileContextMenuHelper, ExportFileContextMenuHelper>();
            serviceCollection.AddTransient<DisplayExportFileToolCommand>();
            serviceCollection.AddTransient<AdvancedExportCommand>();

            RegisterWindow<ImportWindow>(serviceCollection);
            serviceCollection.AddTransient<ImporterCoreViewModel>();
            serviceCollection.AddTransient<IImportFileContextMenuHelper, ImportFileContextMenuHelper>();
            serviceCollection.AddTransient<DisplayImportFileToolCommand>();
            serviceCollection.AddTransient<AdvancedImportCommand>();

            serviceCollection.AddSingleton<IPackFileContextMenuRegistration, ImportExportPackFileContextMenuRegistration>();
        }

        public override void Register(IPluginRegistrar registrar)
        {
            registrar
                .AddEditor<TextEditorViewModel<VariantMeshToXmlConverter>, TextEditorView>(VariantMeshTextEditor, "Variant Mesh Text Editor")
                .AddExtension(".variantmeshdefinition", EditorPriority.High);


            registrar
                .AddEditor<TextEditorViewModel<DefaultTextConverter>, TextEditorView>(TextEditor, "Text Editor")
                .AddToToolsMenu(ToolsMenuSection.Misc)
                .AddExtension(".json", EditorPriority.Default)
                .AddExtension(".xml", EditorPriority.Default)
                .AddExtension(".txt", EditorPriority.Default)
                .AddExtension(".wsmodel", EditorPriority.Default)
                .AddExtension(".xml.material", EditorPriority.Default)
                .AddExtension(".anm.meta.xml", EditorPriority.Default)
                .AddExtension(".bmd.xml", EditorPriority.Default)
                .AddExtension(".csv", EditorPriority.Default)
                .AddExtension(".bnk.xml", EditorPriority.Default)
                .AddExtension(".aproj", EditorPriority.Default)
                .AddExtension(".twui.xml", EditorPriority.Default);
        }
    }

    public class ImportExportPackFileContextMenuRegistration : IPackFileContextMenuRegistration
    {
        public void Register(PackFileContextMenuRegistry registry)
        {
            registry.RegisterPackFileContextMenuItem<AdvancedExportCommand>(ContextMenuType.MainApplication, path: "Export", priority: 10, ContextMenuCluster.Export);
            registry.RegisterPackFileContextMenuItem<AdvancedImportCommand>(ContextMenuType.MainApplication, path: "Import", priority: 20, ContextMenuCluster.FolderOperation);
        }
    }
}
