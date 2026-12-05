using System.Drawing;
using System.Windows;
using Shared.Core.PackFiles;

namespace Editors.TextureImportExport.Importing.Importers.PngToNormalDds
{

    internal class PngToNormalDdsImporter
    {
        private readonly IPackFileService _pfs;
        private readonly IImageSaveHandler _imageSaveHandler;
        public PngToNormalDdsImporter(IPackFileService pfs, IImageSaveHandler imageSaveHandler)
        {
            _pfs = pfs;
            _imageSaveHandler = imageSaveHandler;
        }

        public void Import(String importFilePath)
        {
            try
            {
                //Image image = Image.FromFile(importFilePath);
                Bitmap image = (Bitmap)Image.FromFile(importFilePath);
                ConvertToOrangeNormalMap(image, "C:/franz/", importFilePath);
            }
            catch (NullReferenceException exception)
            {
                MessageBox.Show(exception.Message + importFilePath);
            }
        }

        private void ConvertToOrangeNormalMap(Bitmap image, string outputPath, string fileDirectory)
        {
            //var ms = new MemoryStream(imgBytes);

            //using Image img = Image.FromStream(ms);
            // The loaded bitmap itself, not new Bitmap(image): that copy draws through premultiplied alpha and
            // shifts colour by a step wherever alpha is below 255, and alpha carries data in these maps
            using Bitmap bitmap = image;
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    for (int y = 0; y < bitmap.Height; y++)
                    {
                        var pixel = bitmap.GetPixel(x, y);
                        var G = pixel.G;
                        var A = pixel.A;
                        var R = pixel.R;
                        var B = pixel.B;
                        //var newColor = Color.FromArgb(255, A, G, 255);
                        var newColor = Color.FromArgb(A, R, G, B);
                        bitmap.SetPixel(x, y, newColor);
                    }
                }
                throw new NotImplementedException();
                //_imageSaveHandler.Save(bitmap, fileDirectory);
            }
        }
    }
}
