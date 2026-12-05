using Editors.TextureImportExport.Exporting.Exporters.DdsToMaterialPng;
using Editors.TextureImportExport.Exporting.Exporters.DdsToNormalPng;
using Editors.TextureImportExport.Exporting.Exporters.DdsToPng;
using Editors.TextureImportExport.Exporting.Presentation.DdsToMaterialPng;
using Editors.TextureImportExport.Exporting.Presentation.DdsToNormalPng;
using Editors.TextureImportExport.Exporting.Presentation.DdsToPng;
using Editors.TextureImportExport.Importing.Presentation.PngToDds;
using Microsoft.Extensions.DependencyInjection;
using Shared.Core.Plugins;

[assembly: AssetEditorPlugin(typeof(Editors.TextureImportExport.TextureImportExportPlugin))]

namespace Editors.TextureImportExport
{
    /// <summary>Adds PNG and DDS to the Export and Import windows, which are part of Editors.Shared.Core.</summary>
    public class TextureImportExportPlugin : AssetEditorPlugin
    {
        public override PluginInfo Info => new("texture-import-export", "Texture Import and Export (PNG/DDS)");

        public override void ConfigureServices(IServiceCollection services)
        {
            // Exporters
            services.AddTransient<IExporterViewModel, DdsToPngExporterViewModel>();
            services.AddTransient<IExporterViewModel, DdsToMaterialPngViewModel>();
            services.AddTransient<IExporterViewModel, DdsToNormalPngViewModel>();
            services.AddTransient<IDdsToMaterialPngExporter, DdsToMaterialPngExporter>();
            services.AddTransient<DdsToPngExporter>();
            services.AddTransient<IDdsToNormalPngExporter, DdsToNormalPngExporter>();

            // Importers
            services.AddTransient<IImporterViewModel, PngToDdsImporterViewModel>();

            services.AddScoped<IImageSaveHandler, SystemImageSaveHandler>();
        }
    }
}
