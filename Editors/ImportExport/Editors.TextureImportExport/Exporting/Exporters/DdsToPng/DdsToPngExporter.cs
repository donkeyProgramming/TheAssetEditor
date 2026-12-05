using System.IO;
using Editors.TextureImportExport.Misc;
using Editors.TextureImportExport;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;

namespace Editors.TextureImportExport.Exporting.Exporters.DdsToPng
{
    public class DdsToPngExporter
    {
        private readonly IPackFileService _packFileService;
        private readonly IImageSaveHandler _imageSaveHandler;

        public DdsToPngExporter(IPackFileService pfs, IImageSaveHandler imageSaveHandler)
        {
            _packFileService = pfs;
            _imageSaveHandler = imageSaveHandler;
        }
        internal ExportSupportEnum CanExportFile(PackFile file)
        {
            if (FileExtensionHelper.IsDdsFile(file.Name))
                return ExportSupportEnum.Supported;
            return ExportSupportEnum.NotSupported;
        }

        /// <param name="outputPath">The full path of the .png to write, as picked in the export window.</param>
        public void Export(string outputPath, PackFile file)
        {
            var bytes = file.DataSource.ReadData();
            var imgBytes = TextureHelper.ConvertDdsToPng(bytes);
            _imageSaveHandler.Save(imgBytes, outputPath);
        }

    }
}
