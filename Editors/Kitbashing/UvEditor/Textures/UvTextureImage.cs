using System.IO;
using Pfim;

namespace Editors.KitbasherEditor.UvEditor.Textures
{
    /// <summary>Which of the channels of a texture are shown. Display only, the texture itself is never changed.</summary>
    public readonly record struct UvChannelMask(bool Red, bool Green, bool Blue, bool Alpha)
    {
        public static UvChannelMask All { get; } = new(true, true, true, true);
    }

    /// <summary>A decoded texture as 8 bit BGRA, the layout of a WPF <c>PixelFormats.Bgra32</c>.</summary>
    public sealed class UvTextureImage
    {
        private readonly byte[] _bgra;

        public int Width { get; }
        public int Height { get; }

        private UvTextureImage(int width, int height, byte[] bgra)
        {
            Width = width;
            Height = height;
            _bgra = bgra;
        }

        public static UvTextureImage FromBgra(int width, int height, byte[] bgra)
        {
            ArgumentNullException.ThrowIfNull(bgra);
            if (width <= 0 || height <= 0)
                throw new ArgumentException("The texture has no size.");
            if (bgra.Length != width * height * 4)
                throw new ArgumentException($"{bgra.Length} bytes can not hold a {width}x{height} texture.", nameof(bgra));

            return new UvTextureImage(width, height, (byte[])bgra.Clone());
        }

        /// <summary>Decodes a DDS or TGA file. Only the largest mip level is used. Throws for data Pfim can not read and for formats that are not 24 or 32 bit after decoding.</summary>
        public static UvTextureImage FromImageBytes(byte[] content)
        {
            ArgumentNullException.ThrowIfNull(content);

            using var stream = new MemoryStream(content);
            using var image = Pfimage.FromStream(stream);
            var width = image.Width;
            var height = image.Height;
            var bgra = new byte[width * height * 4];

            switch (image.Format)
            {
                case ImageFormat.Rgba32:
                    for (var y = 0; y < height; y++)
                        Buffer.BlockCopy(image.Data, y * image.Stride, bgra, y * width * 4, width * 4);
                    break;
                case ImageFormat.Rgb24:
                    for (var y = 0; y < height; y++)
                    {
                        for (var x = 0; x < width; x++)
                        {
                            var source = y * image.Stride + x * 3;
                            var target = (y * width + x) * 4;
                            bgra[target] = image.Data[source];
                            bgra[target + 1] = image.Data[source + 1];
                            bgra[target + 2] = image.Data[source + 2];
                            bgra[target + 3] = 255;
                        }
                    }
                    break;
                default:
                    throw new NotSupportedException($"The texture format {image.Format} can not be shown.");
            }

            return new UvTextureImage(width, height, bgra);
        }

        /// <summary>
        /// The pixels as they are shown. A single enabled channel is shown as grey levels. Several enabled channels keep their own value
        /// and the others become 0. With alpha off the image is opaque, and with every channel off it is fully transparent.
        /// </summary>
        public byte[] Render(UvChannelMask mask)
        {
            var result = new byte[_bgra.Length];
            var enabled = (mask.Red ? 1 : 0) + (mask.Green ? 1 : 0) + (mask.Blue ? 1 : 0) + (mask.Alpha ? 1 : 0);
            if (enabled == 0)
                return result;

            for (var i = 0; i < _bgra.Length; i += 4)
            {
                var blue = _bgra[i];
                var green = _bgra[i + 1];
                var red = _bgra[i + 2];
                var alpha = _bgra[i + 3];

                if (enabled == 1)
                {
                    var value = mask.Red ? red : mask.Green ? green : mask.Blue ? blue : alpha;
                    result[i] = value;
                    result[i + 1] = value;
                    result[i + 2] = value;
                    result[i + 3] = 255;
                }
                else
                {
                    result[i] = mask.Blue ? blue : (byte)0;
                    result[i + 1] = mask.Green ? green : (byte)0;
                    result[i + 2] = mask.Red ? red : (byte)0;
                    result[i + 3] = mask.Alpha ? alpha : (byte)255;
                }
            }

            return result;
        }
    }
}
