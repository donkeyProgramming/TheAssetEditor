using System.IO;
using System.Runtime.InteropServices;
using DirectXTexNet;
using Editors.TextureImportExport.Common.Interfaces;
using Editors.TextureImportExport.Importing.Importers.PngToDds.Helpers;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.Settings;
using Shared.GameFormats.RigidModel.Types;

namespace Editors.TextureImportExport.Importing.Importers.PngToDds
{
    public class PngToDdsImporter
    {
        public static PackFile Import(string inputPath, TextureType textureType, GameTypeEnum gameType, string outFileName, bool convertSpecialTexture = true, float alphaThreshold = 0.5f)
        {
            using var scratchImagePng = DirectXTex.Helper.LoadFromWICFile(inputPath, LoadFlags(gameType, textureType));
            return Import(scratchImagePng, textureType, gameType, outFileName, convertSpecialTexture, alphaThreshold);
        }

        /// <summary>
        /// For images that don't exist as files on disk, such as textures embedded in a .glb.
        /// </summary>
        public static PackFile Import(Stream inputStream, TextureType textureType, GameTypeEnum gameType, string outFileName, bool convertSpecialTexture = true, float alphaThreshold = 0.5f)
        {
            using var memoryStream = new MemoryStream();
            inputStream.CopyTo(memoryStream);
            var imageBytes = memoryStream.ToArray();
            var imageHandle = GCHandle.Alloc(imageBytes, GCHandleType.Pinned);
            try
            {
                using var scratchImagePng = DirectXTex.Helper.LoadFromWICMemory(imageHandle.AddrOfPinnedObject(), imageBytes.LongLength, LoadFlags(gameType, textureType));
                return Import(scratchImagePng, textureType, gameType, outFileName, convertSpecialTexture, alphaThreshold);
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
        private static WIC_FLAGS LoadFlags(GameTypeEnum gameType, TextureType textureType) =>
            TexHelper.Instance.IsSRGB(DDSFormatHelper.GetDDSFormat(gameType, textureType)) ? WIC_FLAGS.DEFAULT_SRGB : WIC_FLAGS.IGNORE_SRGB;

        private static PackFile Import(ScratchImage scratchImagePng, TextureType textureType, GameTypeEnum gameType, string outFileName, bool convertSpecialTexture, float alphaThreshold)
        {
            using var processedImage = ImageProcessorFactory.CreateImageProcessor(textureType, convertSpecialTexture).Transform(scratchImagePng);
            using var imageWithMips = processedImage.GenerateMipMaps(TEX_FILTER_FLAGS.DEFAULT, 0);
            var ddsFormat = DDSFormatHelper.GetDDSFormat(gameType, textureType);
            using var ddsImage = imageWithMips.Compress(ddsFormat, TEX_COMPRESS_FLAGS.DEFAULT, alphaThreshold);

            using var ddsMemStream = ddsImage.SaveToDDSMemory(DDS_FLAGS.NONE);
            var ddsBytes = new byte[ddsMemStream.Length];
            ddsMemStream.Read(ddsBytes, 0, ddsBytes.Length);

            return new PackFile(outFileName, new MemorySource(ddsBytes));
        }
    }
}
