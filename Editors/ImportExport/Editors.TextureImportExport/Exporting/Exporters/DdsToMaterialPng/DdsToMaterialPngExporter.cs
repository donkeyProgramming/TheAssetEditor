using System.Drawing;
using System.IO;
using Editors.TextureImportExport.Misc;
using Editors.TextureImportExport;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.GameFormats.RigidModel.Types;
using Editors.TextureImportExport.Importing.Presentation.PngToDds;

namespace Editors.TextureImportExport.Exporting.Exporters.DdsToMaterialPng
{

    public interface IDdsToMaterialPngExporter
    {
        public string Export(string filePath, string outputPath, bool convertToBlenderFormat);
        public ExportSupportEnum CanExportFile(PackFile file);
    }

    public class DdsToMaterialPngExporter : IDdsToMaterialPngExporter
    {
        private readonly IPackFileService _pfs;
        private readonly IImageSaveHandler _imageSaveHandler;
        public DdsToMaterialPngExporter(IPackFileService packFileService, IImageSaveHandler imageSaveHandler)
        {
            _pfs = packFileService;
            _imageSaveHandler = imageSaveHandler;
        }

        public string Export(string filePath, string outputPath, bool convertToBlenderFormat)
        {
            var packFile = _pfs.FindFile(filePath);
            if (packFile == null)            
                return "";

            var fileName = Path.GetFileNameWithoutExtension(
                filePath.Replace('\\', Path.DirectorySeparatorChar));
            var outDirectory = Path.GetDirectoryName(outputPath) ?? string.Empty;
            var outFilePath = Path.Combine(outDirectory, fileName + ".png");

            var bytes = packFile.DataSource.ReadData();
            if (bytes == null || !bytes.Any())
                throw new Exception($"Could not read file data. bytes.Count = {bytes?.Length}");

            var imgBytes = TextureHelper.ConvertDdsToPng(bytes);
            if (imgBytes == null || !imgBytes.Any())
                throw new Exception($"image data invalid/empty. imgBytes.Count = {imgBytes?.Length}");

            if (convertToBlenderFormat)
            {
                imgBytes = ConvertToBlenderFormat(imgBytes);
            }

            _imageSaveHandler.Save(imgBytes, outFilePath);

            return outFilePath;
        }

        public ExportSupportEnum CanExportFile(PackFile file)
        {
            if (!FileExtensionHelper.IsDdsFile(file.Name))
                return ExportSupportEnum.NotSupported;
            if (PngToDdsImporterViewModel.GuessTextureType(Path.GetFileNameWithoutExtension(file.Name)) == TextureType.MaterialMap)
                return ExportSupportEnum.HighPriority;
            return ExportSupportEnum.Supported;
        }

        private static byte[] ConvertToBlenderFormat(byte[] imgBytes)
        {
            using var ms = new MemoryStream(imgBytes);

            // Straight from the stream: new Bitmap(image) copies through a premultiplied draw, which
            // shifts colour by a step wherever alpha is below 255 - and alpha carries data here.
            using var bitmap = new Bitmap(ms);
            var pixels = BitmapPixelBuffer.ReadBgra(bitmap);
            for (var index = 0; index < pixels.Length; index += 4)
            {
                (pixels[index], pixels[index + 2]) = (pixels[index + 2], pixels[index]);
                pixels[index + 3] = 255;
            }

            using var converted = BitmapPixelBuffer.CreateBitmap(bitmap.Width, bitmap.Height, pixels);
            using var output = new MemoryStream();
            converted.Save(output, System.Drawing.Imaging.ImageFormat.Png);
            return output.ToArray();
        }
    }
}
