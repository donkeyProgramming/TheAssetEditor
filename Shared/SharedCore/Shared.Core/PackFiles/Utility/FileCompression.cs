using System.ComponentModel;
using K4os.Compression.LZ4.Encoders;
using K4os.Compression.LZ4.Streams;
using SevenZip;
using SevenZip.Compression.LZMA;
using Shared.Core.Games;
using ZstdSharp;
using ZstdSharp.Unsafe;

namespace Shared.Core.PackFiles.Utility
{
    public static class FileCompression
    {
        private const byte LzmaPropertiesIdentifier = 0x5D;
        private const uint Lz4MagicNumber = 0x184D_2204;
        private const uint ZstdMagicNumber = 0xfd2f_b528;

        public static byte[] Decompress(byte[] data, int outputSize, CompressionFormat compressionFormat)
        {
            using var stream = new MemoryStream(data, false);
            using var reader = new BinaryReader(stream);

            var uncompressedSize = reader.ReadUInt32();
            if (outputSize > uncompressedSize)
                throw new InvalidDataException($"Output size {outputSize:N0} cannot be greater than the uncompressed size {uncompressedSize:N0}.");

            if (compressionFormat == CompressionFormat.Zstd)
                return DecompressZstd(reader.BaseStream, outputSize);
            if (compressionFormat == CompressionFormat.Lz4)
                return DecompressLz4(reader.BaseStream, outputSize);
            else if (compressionFormat == CompressionFormat.Lzma1)
                return DecompressLzma(reader.BaseStream, outputSize);
            else
                throw new InvalidDataException("Uh oh, the data is either not compressed or has some unknown compression format.");
        }

        private static byte[] DecompressZstd(Stream compressedDataStream, int outputSize)
        {
            var output = new byte[outputSize];
            using var decompressionStream = new DecompressionStream(compressedDataStream);
            ReadExactly(decompressionStream, output, 0, outputSize);
            return output;
        }

        private static byte[] DecompressLz4(Stream compressedDataStream, int outputSize)
        {
            var output = new byte[outputSize];
            using var decompressionStream = new LZ4DecoderStream(compressedDataStream, i => new LZ4ChainDecoder(i.BlockSize, 0));
            ReadExactly(decompressionStream, output, 0, outputSize);
            return output;
        }

        private static byte[] DecompressLzma(Stream stream, int outputSize)
        {
            // Read the property bytes
            var lzmaPropertiesSize = 5;
            var lzmaProperties = new byte[lzmaPropertiesSize];
            ReadExactly(stream, lzmaProperties, 0, lzmaPropertiesSize);

            var remainingInputSize = stream.Length - stream.Position;

            var output = new byte[outputSize];
            using var outputStream = new MemoryStream(output, 0, outputSize, writable: true, publiclyVisible: true);

            var decoder = new Decoder();
            decoder.SetDecoderProperties(lzmaProperties);
            decoder.Code(stream, outputStream, remainingInputSize, outputSize, null);

            if (outputStream.Position != outputSize)
                throw new InvalidDataException($"Expected uncompressed bytes {outputSize:N0} but only received {outputStream.Position:N0} decompressed bytes.");

            return output;
        }

        private static void ReadExactly(Stream stream, byte[] buffer, int offset, int count)
        {
            var totalBytesRead = 0;
            while (totalBytesRead < count)
            {
                var bytesRead = stream.Read(buffer, offset + totalBytesRead, count - totalBytesRead);
                if (bytesRead == 0)
                    throw new InvalidDataException($"Requested {count:N0} bytes but only received {totalBytesRead:N0} bytes.");

                totalBytesRead += bytesRead;
            }
        }

        public static byte[] Compress(byte[] data, CompressionFormat compressionFormat)
        {
            if(compressionFormat == CompressionFormat.Zstd)
                return CompressZstd(data);
            else if(compressionFormat == CompressionFormat.Lz4)
                return CompressLz4(data);
            else if (compressionFormat == CompressionFormat.Lzma1)
                return CompressLzma1(data);
            else
                throw new InvalidDataException("Uh oh, the data either cannot be compressed or has some unknown compression format.");
        }

        private static byte[] CompressZstd(byte[] data)
        {
            using var stream = new MemoryStream();
            stream.Write(BitConverter.GetBytes((uint)data.Length));

            using (var compressor = new CompressionStream(stream, 3, leaveOpen: true))
            {
                compressor.SetParameter(ZSTD_cParameter.ZSTD_c_contentSizeFlag, 1);
                compressor.SetParameter(ZSTD_cParameter.ZSTD_c_checksumFlag, 1);
                compressor.SetPledgedSrcSize((ulong)data.Length);
                compressor.Write(data, 0, data.Length);
            }

            return stream.ToArray();
        }


        private static byte[] CompressLz4(byte[] data)
        {
            using var stream = new MemoryStream();
            stream.Write(BitConverter.GetBytes((uint)data.Length));

            using (var encoder = LZ4Stream.Encode(stream, leaveOpen: true))
                encoder.Write(data, 0, data.Length);

            return stream.ToArray();
        }

        private static byte[] CompressLzma1(byte[] data)
        {
            using var stream = new MemoryStream();
            stream.Write(BitConverter.GetBytes(data.Length), 0, 4);

            var encoder = new Encoder();
            encoder.SetCoderProperties(
                [
                    CoderPropID.DictionarySize,
                    CoderPropID.PosStateBits,
                    CoderPropID.LitContextBits,
                    CoderPropID.LitPosBits
                ],
                [
                    0x0040_0000,
                    2,
                    3,
                    0
                ]);

            // Read the property bytes
            encoder.WriteCoderProperties(stream);

            // Write the payload
            using var input = new MemoryStream(data, writable: false);
            encoder.Code(input, stream, input.Length, -1, null);

            return stream.ToArray();
        }

        public static CompressionFormat GetCompressionFormat(byte[] compressionFormatBytes)
        {
            // Lzma1 is identified by the properties
            if (compressionFormatBytes[0] == LzmaPropertiesIdentifier)
                return CompressionFormat.Lzma1;

            // Zstd and Lz4 are identified by their magic numbers
            var magicNumber = BitConverter.ToUInt32(compressionFormatBytes);
            if (magicNumber == ZstdMagicNumber)
                return CompressionFormat.Zstd;
            else if (magicNumber == Lz4MagicNumber)
                return CompressionFormat.Lz4;
            else
                return CompressionFormat.None;
        }

        public static CompressionFormat GetCompressionFormat(GameInformation gameInformation, string fileName)
        {
            if (!gameInformation.SupportsCompression())
                return CompressionFormat.None;

            var extension = Path.GetExtension(fileName);
            var firstFilePathPart = fileName.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).First();

            // We use the root folder for db tables because they don't have an extension
            var isTable = firstFilePathPart == "db" || extension == ".loc";
            if (isTable)
                return gameInformation.TablesCompressionFormat;

            foreach (var (compressionFormat, fileTypes) in gameInformation.FileTypeCompressionFormats)
            {
                if (fileTypes.Contains(extension, StringComparer.OrdinalIgnoreCase))
                    return compressionFormat;
            }

            return gameInformation.DefaultCompressionFormat;
        }
    }
}
