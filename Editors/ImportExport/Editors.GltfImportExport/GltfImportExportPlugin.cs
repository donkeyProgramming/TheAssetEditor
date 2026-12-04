using Editors.GltfImportExport.Exporting.Exporters.RmvToGltf;
using Editors.GltfImportExport.Exporting.Exporters.RmvToGltf.Helpers;
using Editors.GltfImportExport.Exporting.Presentation.RmvToGltf;
using Editors.GltfImportExport.Importing.Importers.GltfToRmv;
using Editors.GltfImportExport.Importing.Importers.GltfToRmv.Helper;
using Editors.GltfImportExport.Importing.Presentation.RmvToGltf;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.DevConfig;
using Shared.Core.Plugins;

[assembly: AssetEditorPlugin(typeof(Editors.GltfImportExport.GltfImportExportPlugin))]

namespace Editors.GltfImportExport
{
    /// <summary>Adds glTF to the Export and Import windows, which are part of Editors.Shared.Core.</summary>
    public class GltfImportExportPlugin : AssetEditorPlugin
    {
        public override PluginInfo Info => new("gltf", "glTF Import and Export");

        public override void ConfigureServices(IServiceCollection services)
        {
            // Exporters
            services.AddTransient<IExporterViewModel, RmvToGltfExporterViewModel>();
            services.AddTransient<IExporterViewModel, RmvToGltfStaticExporterViewModel>();
            services.AddTransient<RmvToGltfExporter>();
            services.AddTransient<IRmvToGltfExporter>(x => x.GetRequiredService<RmvToGltfExporter>());
            services.AddTransient<RmvToGltfStaticExporter>();

            services.AddTransient<GltfMeshBuilder>();
            services.AddTransient<GltfStaticMeshBuilder>();
            services.AddTransient<IGltfTextureHandler, GltfTextureHandler>();
            services.AddTransient<IGltfSceneSaver, GltfSceneSaver>();
            services.AddTransient<GltfSkeletonBuilder>();
            services.AddTransient<GltfAnimationBuilder>();
            services.AddTransient<IGltfAnimationCatalogResolver, GltfAnimationCatalogResolver>();

            // Importers
            services.AddTransient<IImporterViewModel, RmvToGltfImporterViewModel>();
            services.AddTransient<GltfImporter>();
            services.AddTransient<RmvMaterialBuilder>();
            services.AddTransient<IGltfSceneLoader, GltfSceneLoader>();

            RegisterAllAsInterface<IDeveloperConfiguration>(services, ServiceLifetime.Transient);
        }
    }
}
