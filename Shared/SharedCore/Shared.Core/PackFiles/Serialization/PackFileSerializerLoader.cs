using Shared.ByteParsing;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.PackFiles.Serialization
{
    public static class PackFileVersionConverter
    {
        readonly static List<(PackFileVersion EnumValue, string StringValue)> s_values = new List<(PackFileVersion EnumValue, string StringValue)>()
        {
            (PackFileVersion.PFH0,  "PFH0"),
            (PackFileVersion.PFH2,  "PFH2"),
            (PackFileVersion.PFH3,  "PFH3"),
            (PackFileVersion.PFH4,  "PFH4"),
            (PackFileVersion.PFH5,  "PFH5"),
            (PackFileVersion.PFH6,  "PFH6"),
            (PackFileVersion.PFH7,  "PFH7"),
            (PackFileVersion.PFH8,  "PFH8"),
        };

        public static string ToString(PackFileVersion versionEnum) => s_values.First(x => x.EnumValue == versionEnum).StringValue;
        public static PackFileVersion GetEnum(string versionStr) => s_values.First(x => x.StringValue == versionStr.ToUpper()).EnumValue;
    }

    public static class PackFileSerializerLoader
    {
        static readonly ILogger s_logger = Logging.CreateStatic(typeof(PackFileSerializerLoader));

        internal const uint TroySubheaderMarker = 0x12345678;

        internal static PackFileContainer Load(string packFileSystemPath,
            long packFileSize,
            BinaryReader reader,
            IDuplicateFileResolver duplicatePackFileResolver,
            Game game)
        {
            GameInformationDatabase.GetGameById(game);
            try
            {
                var fileNameBuffer = new byte[1024];
                var name = Path.GetFileNameWithoutExtension(packFileSystemPath);
                var header = ReadHeader(reader, game);
                if (header.Version == PackFileVersion.PFH6 && game != Game.Troy)
                    EnsureNotTroyPack(reader, packFileSystemPath, game);
                var output = PackFileContainer.CreatePackFile(name, game, packFileSystemPath, header);
                output.OriginalLoadByteSize = packFileSize;

                // If larger then int.max throw error
                if (output.Header.FileCount > int.MaxValue)
                    throw new Exception("Too many files in packfile!");

                output.FileList = new Dictionary<string, PackFile>((int)output.Header.FileCount);

                var packedFileSourceParent = new PackedFileSourceParent()
                {
                    FilePath = packFileSystemPath,
                    Game = game,
                };

                var offset = output.Header.DataStart;

                // Troy PFH6 packs have PFH5 style file entries
                var entryVersion = header.Version;
                if (header.Version == PackFileVersion.PFH6 && game == Game.Troy)
                    entryVersion = PackFileVersion.PFH5;

                for (var i = 0; i < output.Header.FileCount; i++)
                {
                    uint size;
                    if (output.Header.HasEncryptedIndex)
                        size = FileEncryption.DecryptAndReadU32(reader, (uint)(output.Header.FileCount - i - 1));
                    else
                        size = reader.ReadUInt32();

                    if (output.Header.HasIndexWithTimeStamp)
                        reader.ReadUInt32();

                    // From PFH7 the data's offset is rounded up to a multiple of this if it's not 0
                    byte alignment = 0;
                    if (entryVersion >= PackFileVersion.PFH7)
                        alignment = reader.ReadByte();

                    // In PFH8 padding is added to the data's offset after it has been aligned
                    ushort padding = 0;
                    if (entryVersion >= PackFileVersion.PFH8)
                        padding = reader.ReadUInt16();

                    // In PFH5 this is a generic flag for compression.
                    // From PFH6 this is the compression format itself.
                    byte compressionFormatId = 0;
                    if (entryVersion >= PackFileVersion.PFH5)
                        compressionFormatId = reader.ReadByte();

                    var isCompressed = compressionFormatId != 0;

                    // From PFH6 this is only present if the file is compressed and
                    // the compressed data does not start with it as it does before PFH6
                    uint uncompressedSize = 0;
                    if (isCompressed && entryVersion >= PackFileVersion.PFH6)
                        uncompressedSize = reader.ReadUInt32();

                    // Some of Warhammer's own language packs start paths with a backslash. The game ignores it, as these files replace
                    // the same files without it in the other languages' packs.
                    var fullPackedFileName = IOFunctions.ReadZeroTerminatedAscii(reader, fileNameBuffer).ToLower().TrimStart('\\');
                    var packFileName = Path.GetFileName(fullPackedFileName);
                    var isEncrypted = output.Header.HasEncryptedData;

                    if (alignment != 0)
                        offset = (offset + alignment - 1) / alignment * alignment;

                    offset += padding;

                    var compressionFormat = CompressionFormat.None;
                    if (isCompressed && entryVersion >= PackFileVersion.PFH6)
                        compressionFormat = FileCompression.GetCompressionFormatFromId(compressionFormatId);
                    else if (isCompressed)
                    {
                        var fileHeader = DetectCompressionInfo(reader, offset, size, isEncrypted, game);
                        using var compressionStream = new MemoryStream(fileHeader, false);
                        using var compressionReader = new BinaryReader(compressionStream);
                        uncompressedSize = compressionReader.ReadUInt32();
                        var compressionFormatBytes = compressionReader.ReadBytes(4);
                        compressionFormat = FileCompression.GetCompressionFormat(compressionFormatBytes);
                    }

                    var packedFileSource = new PackedFileSource(packedFileSourceParent, offset, size, isEncrypted, isCompressed, compressionFormat, uncompressedSize)
                    {
                        UncompressedSizePrefix = entryVersion < PackFileVersion.PFH6
                    };
                    var fileContent = new PackFile(packFileName, packedFileSource);

                    if (duplicatePackFileResolver.CheckForDuplicates)
                    {
                        var containsKey = output.ContainsFile(fullPackedFileName);
                        if (containsKey)
                        {
                            if (duplicatePackFileResolver.KeepDuplicateFile(fullPackedFileName))
                            {
                                s_logger.Here().Warning($"Duplicate file found {fullPackedFileName}");
                                output.AddOrUpdateFile(fullPackedFileName + Guid.NewGuid().ToString(), fileContent);
                            }
                        }
                        else
                            output.AddOrUpdateFile(fullPackedFileName, fileContent);
                    }
                    else
                        output.AddOrUpdateFile(fullPackedFileName, fileContent);

                    offset += size;
                }

                return output;
            }
            catch (Exception e)
            {
                s_logger.Here().Error($"Failed to load packfile {packFileSystemPath} - {e.Message}");
                throw;
            }
        }

        // Without its subheader skipped, a Troy mod pack reads as one nameless file of several hundred MB
        private static void EnsureNotTroyPack(BinaryReader reader, string packFileSystemPath, Game game)
        {
            const int subheaderOffset = 28;
            var stream = reader.BaseStream;
            if (stream.Length < subheaderOffset + sizeof(uint))
                return;

            var position = stream.Position;
            stream.Position = subheaderOffset;
            var isTroyPack = reader.ReadUInt32() == TroySubheaderMarker;
            stream.Position = position;

            if (isTroyPack)
            {
                var troy = GameInformationDatabase.GetGameById(Game.Troy).DisplayName;
                var activeGame = GameInformationDatabase.GetGameById(game).DisplayName;
                throw new GameMismatchException($"'{Path.GetFileName(packFileSystemPath)}' is a pack for {troy}, but the active game is {activeGame}. Select {troy} in the settings and restart the application to open it.");
            }
        }

        public static PFHeader ReadHeader(BinaryReader reader, Game game)
        {
            GameInformationDatabase.GetGameById(game);
            var fileNameBuffer = new byte[1024];

            var header_strVersion = new string(reader.ReadChars(4));           // 4
            var header_byteMask = reader.ReadInt32();                          // 8
            var header_referenceFileCount = reader.ReadUInt32();               // 12  
            var header = new PFHeader(header_strVersion, header_byteMask, header_referenceFileCount);

            var pack_file_index_size = reader.ReadUInt32();         // 16
            var pack_file_count = reader.ReadUInt32();              // 20
            var packed_file_index_size = reader.ReadUInt32();       // 24

            if (header.HasEncryptedIndex)
            {
                var filesRemaining = header.ReferenceFileCount;
                packed_file_index_size = FileEncryption.DecryptAndReadU32(reader, filesRemaining);
            }

            // Read the buffer of data stuff
            if (header.Version == PackFileVersion.PFH0)
                header.Buffer = new byte[0];
            else if (header.Version == PackFileVersion.PFH2 || header.Version == PackFileVersion.PFH3)
            {
                header.Buffer = reader.ReadBytes(8);
                // Uint64 timestamp
            }
            else if (header.Version >= PackFileVersion.PFH4)
            {
                // We ignore HasExtendedHeader (RPFM doesn't for some reason) as it's only used in Arena which is
                // no longer a game, no pack in any PFH4 game (Warhammer, Attila, Rome II, Thrones of Britannia)
                // has it set and in the PFH5 games the only packs with it set are data_special.pack in Pharaoh
                // and Pharaoh Dynasties, and their indexes and data don't actually have any extra header bytes.
                // Troy and Pharaoh's executables never test the flag when they read the header and the index.
                //if (header.HasExtendedHeader)
                //    header.Buffer = reader.ReadBytes(24);

                // Only Troy has PFH6 packs with a 280 byte subheader after the timestamp. PFH6 packs for other games have no subheader.
                if (header.Version == PackFileVersion.PFH6 && game == Game.Troy)
                    header.Buffer = reader.ReadBytes(4 + 280);
                else
                    header.Buffer = reader.ReadBytes(4);
            }
            else
                throw new Exception($"Unknown packfile type {header.PackFileType}");

            for (var i = 0; i < header.ReferenceFileCount; i++)
                header.DependantFiles.Add(IOFunctions.ReadZeroTerminatedAscii(reader, fileNameBuffer));

            header.DataStart = 24 + (uint)header.Buffer.Length + pack_file_index_size + packed_file_index_size;
            header.FileCount = pack_file_count;

            return header;
        }

        private static byte[] DetectCompressionInfo(BinaryReader reader, long dataOffset, uint entrySize, bool isEncrypted, Game game)
        {
            if (entrySize <= 8 || !isEncrypted && entrySize == 0)
                return [];

            var headerLen = 8;
            var header = new byte[headerLen];

            var savedPos = reader.BaseStream.Position;

            reader.BaseStream.Seek(dataOffset, SeekOrigin.Begin);
            reader.Read(header, 0, headerLen);
            reader.BaseStream.Seek(savedPos, SeekOrigin.Begin);

            if (isEncrypted)
                FileEncryption.DecryptInPlace(header, entrySize, game: game);

            return header;
        }
    }
}
