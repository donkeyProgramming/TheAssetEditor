using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameWorld.Core.Rendering;
using GameWorld.Core.WpfWindow;
using Microsoft.Xna.Framework.Graphics;
using Shared.Core.PackFiles.Models;

namespace Editors.TextureEditor.ViewModels
{
    public class TextureBuilder : IDisposable
    {
        private readonly IScopedResourceLibrary _resourceLib;
        private readonly TextureToTextureRenderer _textureRenderer;
        private readonly IWpfGame _wpfGame;
        private readonly IGraphicsResourceCreator _graphicsResourceCreator;
        private bool _isDisposed;

        public TextureBuilder(IScopedResourceLibrary resourceLibrary, IWpfGame wpfGame, IGraphicsResourceCreator graphicsResourceCreator)
        {
            _resourceLib = resourceLibrary;
            _wpfGame = wpfGame;
            _graphicsResourceCreator = graphicsResourceCreator;
            _wpfGame.ForceEnsureCreated();

            _textureRenderer = new TextureToTextureRenderer(_wpfGame.GraphicsDevice, _graphicsResourceCreator.CreateSpriteBatch(), _resourceLib, _graphicsResourceCreator);
        }

        public void Build(TexturePreviewViewModel viewModel, PackFile image)
        {
            var texture = _resourceLib.ForceLoadImage(image, out var imageInformation);

            viewModel.SetImageInformation(imageInformation);
            viewModel.PreviewImage = DoSomething(texture);
            viewModel.FormatRgbaCheckbox = true;

            _graphicsResourceCreator.DisposeTracked(texture);
        }

        ImageSource[] DoSomething(Texture2D texture)
        {
            var previewImages = new ImageSource[5];

            var imageGenerationSettings = new TextureToTextureRenderer.DrawSettings[5];
            imageGenerationSettings[0] = new TextureToTextureRenderer.DrawSettings();
            imageGenerationSettings[1] = new TextureToTextureRenderer.DrawSettings() { OnlyRed = true };
            imageGenerationSettings[2] = new TextureToTextureRenderer.DrawSettings() { OnlyGreen = true };
            imageGenerationSettings[3] = new TextureToTextureRenderer.DrawSettings() { OnlyBlue = true };
            imageGenerationSettings[4] = new TextureToTextureRenderer.DrawSettings() { OnlyAlpha = true };

            for (var i = 0; i < imageGenerationSettings.Count(); i++)
            {
                var renderedTexture = _textureRenderer.RenderToTexture(texture, texture.Width, texture.Height, imageGenerationSettings[i]);
                using var sourceBitmap = new Bitmap(texture.Width, texture.Height);
                using var g = Graphics.FromImage(sourceBitmap);

                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                DrawCheckerBoard(g, texture.Width, texture.Height);
                var bitmap = ConvertTextureToImage(renderedTexture);
                g.DrawImage(bitmap, 0, 0);
                previewImages[i] = BitmapToImageSource(sourceBitmap);

                _graphicsResourceCreator.DisposeTracked(renderedTexture);
            }

            return previewImages;
        }

        public static void DrawCheckerBoard(Graphics g, int width, int height)
        {
            var size = 50;
            var countX = width / size + 1;
            var countY = height / size + 1;
            using var blackBrush = new SolidBrush(System.Drawing.Color.DarkGray);
            using var whiteBrush = new SolidBrush(System.Drawing.Color.LightGray);

            for (var i = 0; i < countX; i++)
            {
                for (var j = 0; j < countY; j++)
                {
                    if (j % 2 == 0 && i % 2 == 0 || j % 2 != 0 && i % 2 != 0)
                        g.FillRectangle(blackBrush, i * size, j * size, size, size);
                    else if (j % 2 == 0 && i % 2 != 0 || j % 2 != 0 && i % 2 == 0)
                        g.FillRectangle(whiteBrush, i * size, j * size, size, size);
                }
            }
        }

        public static Image ConvertTextureToImage(Texture2D texture)
        {
            using var stream = new MemoryStream();
            texture.SaveAsPng(stream, texture.Width, texture.Height);
            stream.Seek(0, SeekOrigin.Begin);
            return Image.FromStream(stream);
        }

        public static BitmapImage BitmapToImageSource(Image bitmap)
        {
            using var memory = new MemoryStream();
            bitmap.Save(memory, System.Drawing.Imaging.ImageFormat.Bmp);
            memory.Position = 0;
            var bitmapImage = new BitmapImage();
            bitmapImage.BeginInit();
            bitmapImage.StreamSource = memory;
            bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
            bitmapImage.EndInit();

            return bitmapImage;
        }

        public void Dispose()
        {
            if (_isDisposed)
                return;

            _isDisposed = true;
            _textureRenderer.Dispose();
        }
    }
}
