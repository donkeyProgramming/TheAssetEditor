using System.IO;
using GameWorld.Core.Services;
using Microsoft.Xna.Framework.Graphics;
using Pfim;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;

namespace GameWorld.Core.Rendering
{
    public static class ImageLoader
    {
        private static readonly ILogger _logger = Logging.CreateStatic(typeof(ImageLoader));

        // The given file itself. Looking its path up finds the copy in the pack loaded last.
        public static Texture2D LoadTextureAsTexture2d(PackFile file, GraphicsDevice device, out ImageInformation imageInfo, IGraphicsResourceCreator graphicsResourceCreator = null)
        {
            return CreateTexture(file.Name, file.DataSource.ReadData(), device, out imageInfo, graphicsResourceCreator);
        }

        public static void SaveTexture(Texture2D texture, string path)
        {
            using var stream = new FileStream(path, FileMode.OpenOrCreate);
            texture.SaveAsPng(stream, texture.Width, texture.Height);
        }

        private static byte[] GetFileBytes(IPackFileService packFileService, string fileName, bool fromFile)
        {
            if (fromFile)
            {
                if (File.Exists(fileName) == false)
                {
                    _logger.Here().Error($"Unable to find texture: {fileName}");
                    return null;
                }

                var imageContent = File.ReadAllBytes(fileName);
                return imageContent;
            }
            else
            {
                var imageFile = packFileService.FindFile(fileName);
                if (imageFile == null)
                    return null;
                var imageContent = imageFile.DataSource.ReadData();
                return imageContent;
            }
        }

        public static IImage LoadImageFromBytes(byte[] imageContent, out ImageInformation out_imageInfo)
        {
            using var stream = new MemoryStream(imageContent);
            var image = Pfimage.FromStream(stream);

            out_imageInfo = new ImageInformation();
            out_imageInfo.SetFromImage(image);

            return image;
        }

        // Pfim pads the rows of mips smaller than a 4x4 block
        internal static byte[] GetPixels(IImage image, MipMapOffset mipmap)
        {
            var rowLength = mipmap.Width * 4;
            var pixels = new byte[rowLength * mipmap.Height];
            for (var y = 0; y < mipmap.Height; y++)
                Array.Copy(image.Data, mipmap.DataOffset + y * mipmap.Stride, pixels, y * rowLength, rowLength);
            return pixels;
        }

        private static Texture2D ConvertTexture2D(string fileName, IImage image, GraphicsDevice device, IGraphicsResourceCreator graphicsResourceCreator)
        {
            Texture2D? texture = null;
            if (image.Format == ImageFormat.Rgba32)
            {
                try
                {
                    if (graphicsResourceCreator == null)
                        texture = new Texture2D(device, image.Width, image.Height, true, SurfaceFormat.Bgra32);
                    else
                        texture = graphicsResourceCreator.CreateTexture2D(image.Width, image.Height, true, SurfaceFormat.Bgra32);
                    texture.SetData(0, null, image.Data, 0, image.DataLen);
                }
                catch
                {
                    _logger.Here().Error($"Error loading texture ({fileName} - with format {image.Format}, tried loading as {ImageFormat.Rgba32})");
                }
            }

            if (texture == null)
            {
                _logger.Here().Error($"Error loading texture ({fileName} - Unknown texture format {image.Format})");
                return null;
            }

            // Load mipmaps
            for (var i = 0; i < image.MipMaps.Length; i++)
            {
                try
                {
                    var mipmap = image.MipMaps[i];
                    var pixels = GetPixels(image, mipmap);
                    texture.SetData(i + 1, null, pixels, 0, pixels.Length);
                }
                catch
                {
                    _logger.Here().Warning($"Error loading Mipmap [{i}]");
                }
            }

            return texture;
        }

        // Textures are unpacked to 32 bits, so a building's 33 at their full 2048 would take 700 MB
        const int MaxArrayTextureSize = 1024;

        public static Texture2D? LoadTextureArray(IReadOnlyList<string> fileNames, IPackFileService pfs, IGraphicsResourceCreator graphicsResourceCreator)
        {
            // A list can name a file twice
            var contents = fileNames.Distinct().ToDictionary(x => x, x => GetFileBytes(pfs, x, false));
            var images = contents
                .AsParallel()
                .Where(x => x.Value != null)
                .Select(x => (x.Key, Image: LoadImageFromBytes(x.Value, out _)))
                .Where(x => x.Image.Format == ImageFormat.Rgba32)
                .ToDictionary(x => x.Key, x => x.Image);
            if (images.Count == 0)
                return null;

            var smallest = images.Values.OrderBy(x => x.Width).ThenBy(x => x.Height).First();
            var width = Math.Min(MaxArrayTextureSize, smallest.Width);
            var height = Math.Max(1, smallest.Height * width / smallest.Width);
            var texture = graphicsResourceCreator.CreateTextureArray(width, height, fileNames.Count, SurfaceFormat.Bgra32);
            for (var slice = 0; slice < fileNames.Count; slice++)
            {
                if (images.TryGetValue(fileNames[slice], out var image) == false)
                {
                    _logger.Here().Error($"Unable to load texture {fileNames[slice]} of a texture list");
                    continue;
                }

                var level = 0;
                if (image.Width == width && image.Height == height)
                    texture.SetData(level++, slice, null, image.Data, 0, width * height * 4);
                foreach (var mipmap in image.MipMaps)
                {
                    var levelWidth = Math.Max(1, width >> level);
                    var levelHeight = Math.Max(1, height >> level);
                    if (level < texture.LevelCount && mipmap.Width == levelWidth && mipmap.Height == levelHeight)
                        texture.SetData(level++, slice, null, GetPixels(image, mipmap), 0, levelWidth * levelHeight * 4);
                }

                if (level == 0)
                    _logger.Here().Error($"Texture {fileNames[slice]} has no {width}x{height} version for its texture list");
            }

            return texture;
        }

        public static Texture2D LoadTextureAsTexture2d(string fileName, IPackFileService pfs, GraphicsDevice device, out ImageInformation out_imageInfo, bool fromFile, IGraphicsResourceCreator graphicsResourceCreator = null)
        {
            out_imageInfo = null;
            var imageContent = GetFileBytes(pfs, fileName, fromFile);
            if (imageContent == null)
                return null;

            return CreateTexture(fileName, imageContent, device, out out_imageInfo, graphicsResourceCreator);
        }

        private static Texture2D CreateTexture(string fileName, byte[] imageContent, GraphicsDevice device, out ImageInformation out_imageInfo, IGraphicsResourceCreator graphicsResourceCreator)
        {
            // Pfim only reads DDS and TGA
            var extension = Path.GetExtension(fileName).ToLower();
            if (extension is ".png" or ".jpeg" or ".jpg")
            {
                using var stream = new MemoryStream(imageContent);
                var texture = graphicsResourceCreator == null
                    ? Texture2D.FromStream(device, stream)
                    : graphicsResourceCreator.CreateTextureFromStream(stream);
                out_imageInfo = new ImageInformation() { Format = ImageFormat.Rgba32, Width = texture.Width, Height = texture.Height, BitsPerPixel = 32 };
                return texture;
            }

            var image = LoadImageFromBytes(imageContent, out out_imageInfo);
            if (image == null)
                return null;

            return ConvertTexture2D(fileName, image, device, graphicsResourceCreator);
        }
    }
}
