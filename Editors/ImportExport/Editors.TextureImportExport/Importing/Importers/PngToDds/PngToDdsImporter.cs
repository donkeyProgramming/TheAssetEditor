using System.IO;
using System.Runtime.InteropServices;
using DirectXTexNet;
using Editors.TextureImportExport.Common.Interfaces;
using Editors.TextureImportExport.Importing.Importers.PngToDds.Helpers;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.GameFormats.RigidModel.Types;

namespace Editors.TextureImportExport.Importing.Importers.PngToDds
{
    public class PngToDdsImporter
    {
        public static PackFile Import(string inputPath, TextureType textureType, Game game, string outFileName, bool convertSpecialTexture = true, float alphaThreshold = 0.5f)
        {
            using var scratchImagePng = DirectXTex.Helper.LoadFromWICFile(inputPath, LoadFlags(game, textureType));
            return Import(scratchImagePng, textureType, game, outFileName, convertSpecialTexture, alphaThreshold);
        }

        /// <summary>
        /// For images that don't exist as files on disk, such as textures embedded in a .glb.
        /// </summary>
        public static PackFile Import(Stream inputStream, TextureType textureType, Game game, string outFileName, bool convertSpecialTexture = true, float alphaThreshold = 0.5f)
        {
            using var memoryStream = new MemoryStream();
            inputStream.CopyTo(memoryStream);
            var imageBytes = memoryStream.ToArray();
            var imageHandle = GCHandle.Alloc(imageBytes, GCHandleType.Pinned);
            try
            {
                using var scratchImagePng = DirectXTex.Helper.LoadFromWICMemory(imageHandle.AddrOfPinnedObject(), imageBytes.LongLength, LoadFlags(game, textureType));
                return Import(scratchImagePng, textureType, game, outFileName, convertSpecialTexture, alphaThreshold);
            }
            finally
            {
                imageHandle.Free();
            }
        }

        /// <summary>
        /// Colour textures go into an sRGB .dds, so they are loaded as sRGB and stored as they are. Normal maps and
        /// masks are data and go into a plain UNORM .dds: loaded as sRGB, compressing would convert them to linear
        /// and darken them (a mask's mid grey 135 was stored as 61), so they are loaded with no colour space.
        /// </summary>
        private static WIC_FLAGS LoadFlags(Game game, TextureType textureType) =>
            TexHelper.Instance.IsSRGB(DDSFormatHelper.GetDDSFormat(game, textureType)) ? WIC_FLAGS.DEFAULT_SRGB : WIC_FLAGS.IGNORE_SRGB;

        private static PackFile Import(ScratchImage scratchImagePng, TextureType textureType, Game game, string outFileName, bool convertSpecialTexture, float alphaThreshold)
        {
            using var eightBitImage = ToEightBit(scratchImagePng, game, textureType);
            using var processedImage = ImageProcessorFactory.CreateImageProcessor(textureType, convertSpecialTexture).Transform(eightBitImage ?? scratchImagePng);
            using var imageWithMips = processedImage.GenerateMipMaps(TEX_FILTER_FLAGS.DEFAULT, 0);
            var ddsFormat = DDSFormatHelper.GetDDSFormat(game, textureType);
            using var ddsImage = imageWithMips.Compress(ddsFormat, TEX_COMPRESS_FLAGS.DEFAULT, alphaThreshold);

            using var ddsMemStream = ddsImage.SaveToDDSMemory(DDS_FLAGS.NONE);
            var ddsBytes = new byte[ddsMemStream.Length];
            ddsMemStream.Read(ddsBytes, 0, ddsBytes.Length);

            return new PackFile(outFileName, new MemorySource(ddsBytes));
        }

        /// <summary>
        /// The image in 8 bits per channel, or null if it already is. A 16-bit PNG, as Blender can save, loads with 16
        /// bits per channel, which the conversions work on in 8. Only the bit depth changes: a colour texture is
        /// marked sRGB again afterwards rather than converted, as an 8-bit PNG of it is loaded.
        /// </summary>
        private static ScratchImage? ToEightBit(ScratchImage image, Game game, TextureType textureType)
        {
            var format = image.GetMetadata().Format;
            if (format is DXGI_FORMAT.R8G8B8A8_UNORM or DXGI_FORMAT.R8G8B8A8_UNORM_SRGB or DXGI_FORMAT.B8G8R8A8_UNORM or DXGI_FORMAT.B8G8R8A8_UNORM_SRGB)
                return null;

            var converted = image.Convert(DXGI_FORMAT.R8G8B8A8_UNORM, TEX_FILTER_FLAGS.DEFAULT, 0.5f);
            if (TexHelper.Instance.IsSRGB(DDSFormatHelper.GetDDSFormat(game, textureType)))
                converted.OverrideFormat(DXGI_FORMAT.R8G8B8A8_UNORM_SRGB);
            return converted;
        }
    }
}
