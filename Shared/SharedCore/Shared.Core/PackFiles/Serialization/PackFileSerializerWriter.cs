using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.Containers;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.PackFiles.Serialization
{
    record FileCompressionInfo(CompressionFormat IntendedCompressionFormat, bool DecompressBeforeSaving);

    class PackFileWriteInformation(PackFile pf, string fullFileName, long sizePosition, FileCompressionInfo compressionInfo)
    {
        public PackFile PackFile { get; set; } = pf;
        public string FullFileName { get; set; } = fullFileName;
        public long SizePosition { get; set; } = sizePosition;
        public long UncompressedSizePosition { get; set; }
        public FileCompressionInfo CompressionInfo { get; set; } = compressionInfo;
    }

    // The data source a saved file should read from once the new pack is in place, and the hash of the bytes written for it
    record PackFileSourceUpdate(PackFile PackFile, string Path, PackedFileSource NewSource, byte[] WrittenHash);

    record PendingFile(PackFileWriteInformation WriteInformation, Task<byte[]> Data, int UncompressedSize);

    static class PackFileSerializerWriter
    {
        // The maximum combined size of the files in memory at once. A file bigger than this is saved on its own.
        internal const long MaxPendingSize = 256L * 1024 * 1024;

        private static readonly ILogger _logger = Logging.CreateStatic(typeof(PackFileSerializerWriter));
        private static readonly IReadOnlyList<(string Path, string Content)> PackFileCorruptionDetectionFiles =
        [
            (@"!!!packfile_corruction_detection\packfile_corruction_detection_1.txt", "This file is here to validate that the packfile has not been corrupted while saving. This is check 1"),
            (@"packfile_corruction_detection\packfile_corruction_detection_2.txt", "This file is here to validate that the packfile has not been corrupted while saving. This is check 2"),
            (@"zzzz_packfile_corruction_detection\packfile_corruction_detection_3.txt", "This file is here to validate that the packfile has not been corrupted while saving. This is check 3")
        ];

        // Returns the new data sources rather than applying them: they point into outputFileName,
        // which only holds this layout once the caller has moved the written file into place
        public static IReadOnlyList<PackFileSourceUpdate> SaveToByteArray(string outputFileName, PackFileContainer container, BinaryWriter writer, GameInformation currentGameInformation)
        {
            GameInformationDatabase.GetGameById(currentGameInformation.Game);
            GameInformationDatabase.ValidateGame(currentGameInformation, container.PackFileSettings.Game);
            var stopWatch = Stopwatch.StartNew();

            var enableCorruptionDetection = container.PackFileSettings.EnablePackFileCorruptionDetection;
            var allFiles = container.GetAllFiles();
            var filesToSerialize = allFiles.Where(x => !enableCorruptionDetection || !IsCorruptionDetectionFile(x.Key));
            var sortedFiles = filesToSerialize.OrderBy(x => x.Key, PackFileSortHelper.PathComparer).ToList();
            foreach (var file in sortedFiles.Select(x => x.Value))
            {
                if (file.DataSource is PackedFileSource source)
                    source.Parent.EnsureGame(currentGameInformation.Game);
            }

            if (enableCorruptionDetection)
                AddCorruptionDetectionFiles(sortedFiles);

            var numFiles = sortedFiles.Count;
            var packFileName = container.Name;
            _logger.Here().Information("Saving packfile {PackFileName} v={PackFileVersion} with {NumFiles} files to {OutputFileName}. Current game = {Game}", packFileName, container.Header.Version, numFiles, outputFileName, currentGameInformation.DisplayName);

            // Only Arena has ever used an encrypted file list
            if (container.Header.HasEncryptedIndex)
                throw new InvalidOperationException("Saving packs with an encrypted file list is not supported.");

            var hasSubheader = false;
            var entryVersion = container.Header.Version;
            if (currentGameInformation.Game == Game.Troy && container.Header.Version == PackFileVersion.PFH6)
            {
                // Troy PFH6 packs have PFH5 style file entries
                entryVersion = PackFileVersion.PFH5;

                // Troy only skips the subheader when finding the file index of a mod pack with no flags (byte mask 3),
                // so any other pack, such as a mod pack with flags, is saved as PFH5 instead of PFH6
                if (container.Header.ByteMask == (int)PackFileType.MOD)
                    hasSubheader = true;
                else
                    container.Header.Version = PackFileVersion.PFH5;
            }

            var fileMetaDataTable = BuildMetaDataTable(sortedFiles, container, currentGameInformation);
            var headerSpecificBytes = ComputeFileHeaderSpecificByte(container, entryVersion);
            var fileNamesOffset = ComputeFileNameOffset(headerSpecificBytes, fileMetaDataTable, entryVersion);

            // Update and write header
            container.Header.FileCount = (uint)numFiles;
            WriteHeader(container.Header, (uint)fileNamesOffset, hasSubheader, writer);

            // Write the core of the file
            SerialiseFileTable(fileMetaDataTable, container, entryVersion, writer);
            var sourceUpdates = SerialiseFileBlob(outputFileName, fileMetaDataTable, entryVersion, container.Header.HasEncryptedData, writer, currentGameInformation.Game);
            VerifyWrittenPack(outputFileName, writer, sourceUpdates, currentGameInformation.Game);

            if (enableCorruptionDetection)
                ValidateCorruptionDetectionFiles(outputFileName, writer, currentGameInformation.Game);
            
            stopWatch.Stop();
            _logger.Here().Information("Saving packfile {PackFileName} completed in {ElapsedMilliseconds} ms", packFileName, stopWatch.ElapsedMilliseconds);
            return sourceUpdates;
        }

        // Reads back the pack just written and checks it lists exactly the files written, at the offsets and sizes
        // they were written with, all inside the file, and that each file's bytes read back as they were written.
        // Each file's source is read only once, by the writing, which checks every file it compresses decompresses to
        // the source's data, so together they check each file in the pack against its source. The files are read back
        // a piece at a time, so a large pack doesn't have to fit in memory. Unlike the corruption detection files it adds
        // nothing to the pack.
        internal static void VerifyWrittenPack(string outputFileName, BinaryWriter writer, IReadOnlyList<PackFileSourceUpdate> written, Game game)
        {
            writer.Flush();
            var stream = writer.BaseStream;
            if (!stream.CanRead || !stream.CanSeek)
                throw new InvalidOperationException("Verifying a saved pack requires a readable, seekable output stream.");

            var originalPosition = stream.Position;
            PackFileContainer readBack;
            try
            {
                stream.Position = 0;
                using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
                readBack = PackFileSerializerLoader.Load(outputFileName, stream.Length, reader, new CaPackDuplicateFileResolver(), game);
            }
            catch (Exception e)
            {
                throw new InvalidDataException($"The saved pack could not be read back, so it was not used: {e.Message}", e);
            }
            finally
            {
                stream.Position = originalPosition;
            }

            if (readBack.GetFileCount() != written.Count)
                throw new InvalidDataException($"The saved pack lists {readBack.GetFileCount()} files but {written.Count} were written, so it was not used.");

            foreach (var file in written)
            {
                if (readBack.FindFile(file.Path)?.DataSource is not PackedFileSource entry)
                    throw new InvalidDataException($"The saved pack is missing '{file.Path}', so it was not used.");

                if (entry.Offset != file.NewSource.Offset || entry.Size != file.NewSource.Size || entry.Offset + entry.Size > stream.Length)
                    throw new InvalidDataException($"The saved pack's entry for '{file.Path}' does not match the data written, so it was not used.");

                if (HashStoredBytes(entry, stream).AsSpan().SequenceEqual(file.WrittenHash) == false)
                    throw new InvalidDataException($"The saved pack's copy of '{file.Path}' differs from what was written for it, so it was not used.");
            }
            stream.Position = originalPosition;
        }

        private static byte[] HashStoredBytes(PackedFileSource entry, Stream stream)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[(int)Math.Min(entry.Size, 1024 * 1024)];
            stream.Position = entry.Offset;
            var remaining = entry.Size;
            while (remaining > 0)
            {
                var read = stream.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                if (read == 0)
                    break;
                hash.AppendData(buffer, 0, read);
                remaining -= read;
            }
            return hash.GetHashAndReset();
        }

        private static bool IsCorruptionDetectionFile(string relativePath)
        {
            var normalizedPath = PathNormalization.NormalizeFileName(relativePath);
            var fileName = Path.GetFileName(normalizedPath);
            return PackFileCorruptionDetectionFiles.Any(x =>
                string.Equals(normalizedPath, PathNormalization.NormalizeFileName(x.Path), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, Path.GetFileName(x.Path), StringComparison.OrdinalIgnoreCase));
        }

        private static void AddCorruptionDetectionFiles(List<KeyValuePair<string, PackFile>> sortedFiles)
        {
            foreach (var detectionFile in PackFileCorruptionDetectionFiles)
            {
                var bytes = Encoding.UTF8.GetBytes(detectionFile.Content);
                var packFile = new PackFile(Path.GetFileName(detectionFile.Path), new MemorySource(bytes));
                sortedFiles.Add(new KeyValuePair<string, PackFile>(detectionFile.Path, packFile));
            }

            sortedFiles.Sort((left, right) => PackFileSortHelper.PathComparer.Compare(left.Key, right.Key));
        }

        private static void ValidateCorruptionDetectionFiles(string outputFileName, BinaryWriter writer, Game game)
        {
            writer.Flush();
            var stream = writer.BaseStream;
            if (!stream.CanRead || !stream.CanSeek)
                throw new InvalidOperationException("Packfile corruption detection requires a readable, seekable output stream.");

            var originalPosition = stream.Position;
            stream.Position = 0;
            // The loaded copy is only checked and dropped, so there is nothing to ask the user about a duplicate
            var loadedPack = PackFileSerializerLoader.Load(outputFileName, stream.Length, new BinaryReader(stream, Encoding.UTF8, leaveOpen: true), new RecordingDuplicateFileResolver(), game);
            stream.Position = originalPosition;

            foreach (var detectionFile in PackFileCorruptionDetectionFiles)
            {
                var packFile = loadedPack.FindFile(detectionFile.Path)
                    ?? throw new InvalidDataException($"Packfile corruption detection failed. Missing validation file '{detectionFile.Path}'.");

                var actualContent = Encoding.UTF8.GetString(packFile.DataSource is PackedFileSource packedFileSource
                    ? packedFileSource.ReadData(stream)
                    : packFile.DataSource.ReadData());
                if (!string.Equals(actualContent, detectionFile.Content, StringComparison.Ordinal))
                    throw new InvalidDataException($"Packfile corruption detection failed. Validation file '{detectionFile.Path}' had unexpected content.");
            }
        }

        static void WriteSubheader(BinaryWriter writer)
        {
            // Marker
            writer.Write(PackFileSerializerLoader.TroySubheaderMarker);

            // Subheader version
            writer.Write(1u);

            // Game version and build number
            writer.Write(0u);
            writer.Write(0u);

            // Authoring tool
            writer.Write(Encoding.ASCII.GetBytes("AE".PadRight(8, '\0')));

            // Unused
            writer.Write(new byte[256]);
        }

        static void WriteHeader(PFHeader header, uint fileContentSize, bool hasSubheader, BinaryWriter writer)
        {
            _logger.Here().Information("Starting write Header");

            var packFileTypeStr = PackFileVersionConverter.ToString(header.Version);        // 4
            foreach (var c in packFileTypeStr)
                writer.Write(c);

            writer.Write(header.ByteMask);                                                  // 8
            writer.Write(header.DependantFiles.Count);                                      // 12

            var pack_file_index_size = 0;
            foreach (var file in header.DependantFiles)
                pack_file_index_size += Encoding.UTF8.GetByteCount(file) + 1;

            writer.Write(pack_file_index_size);                                             // 16
            writer.Write(header.FileCount);                                                 // 20
            writer.Write(fileContentSize);                                                  // 24

            switch (header.Version)
            {
                case PackFileVersion.PFH0:
                    break;// Nothing needed to do
                case PackFileVersion.PFH2:
                case PackFileVersion.PFH3: // 64 bit timestamp
                    writer.Write(0);
                    writer.Write(0);
                    break;
                case PackFileVersion.PFH4:
                case PackFileVersion.PFH5:
                case PackFileVersion.PFH6:
                case PackFileVersion.PFH7:
                case PackFileVersion.PFH8:
                    writer.Write(PFHeader.DefaultTimeStamp);

                    // Only Troy mod packs, which are PFH6, have a subheader after the timestamp
                    if (hasSubheader)
                        WriteSubheader(writer);
                    break;
                default:
                    throw new Exception("Not supported packfile type");
            }

            foreach (var file in header.DependantFiles)
            {
                var fileNameBytes = Encoding.UTF8.GetBytes(file);
                writer.Write(fileNameBytes);
                writer.Write((byte)0);
            }

            _logger.Here().Information("Finished writing");
        }

        static long ComputeFileHeaderSpecificByte(PackFileContainer container, PackFileVersion version)
        {
            long headerSpecificBytes = 0;
            if (container.Header.HasIndexWithTimeStamp)
                headerSpecificBytes += 4;
            if (version >= PackFileVersion.PFH5)
                headerSpecificBytes += 1; // Compression
            if (version >= PackFileVersion.PFH7)
                headerSpecificBytes += 1; // Alignment
            if (version >= PackFileVersion.PFH8)
                headerSpecificBytes += 2; // Padding

            return headerSpecificBytes;
        }

        static long ComputeFileNameOffset(long headerSpecificBytePerFile, IList<PackFileWriteInformation> fileMetaDataTable, PackFileVersion version)
        {
            long fileNamesOffset = 0;
            foreach (var file in fileMetaDataTable)
            {
                var fileSize = 4;
                var zeroTerminator = 1;
                var fileNameBytes = Encoding.UTF8.GetByteCount(file.FullFileName);
                fileNamesOffset += fileSize + headerSpecificBytePerFile + fileNameBytes + zeroTerminator;

                // From PFH6 compressed files have their uncompressed size in the index
                if (version >= PackFileVersion.PFH6 && file.CompressionInfo.IntendedCompressionFormat != CompressionFormat.None)
                    fileNamesOffset += 4;
            }

            return fileNamesOffset;
        }
         
        public static FileCompressionInfo DetermineFileCompression(GameInformation currentGameInformation, string fullFileName, CompressionFormat currentFileCompressionFormat)
        {
            var gameSupportsCompression = currentGameInformation.SupportsCompression();

            var targetFileCompressionFormat = FileCompression.GetCompressionFormat(currentGameInformation, fullFileName);
            var isFileCompressed = currentFileCompressionFormat != CompressionFormat.None;

            if (isFileCompressed == false)
            {
                if (gameSupportsCompression)
                {
                    // Case 1 - Not a compressed file, going to a packfile/game with compression
                    return new FileCompressionInfo(targetFileCompressionFormat, true);
                }
                else
                {
                    // Case 2 - Not a compressed file, going to a packfile/game without compression
                    return new FileCompressionInfo(CompressionFormat.None, false);
                }
            }
            else
            {
                if (gameSupportsCompression)
                {
                    // Case 3 - A compressed file, going to a packfile/game with compression. Same target and source format
                    if (currentFileCompressionFormat == targetFileCompressionFormat)
                        return new FileCompressionInfo(targetFileCompressionFormat, false);

                    // Case 4 - A compressed file, going to a packfile/game with compression. Different target and source format
                    return new FileCompressionInfo(targetFileCompressionFormat, true);
                }
                else
                {
                    // Case 5 - A compressed file, going to a packfile/game without compression
                    return new FileCompressionInfo(CompressionFormat.None, true);
                }
            }
        }

        public static List<PackFileWriteInformation> BuildMetaDataTable(IList<KeyValuePair<string, PackFile>> sortedFiles, PackFileContainer container, GameInformation currentGameInformation)
        {
            _logger.Here().Information("Starting to build FileTable");

            var filesToWrite = new List<PackFileWriteInformation>();
            foreach (var file in sortedFiles)
            {
                var packFile = file.Value;
                var fileCompressionInfo = DetermineFileCompression(currentGameInformation, file.Key, packFile.DataSource.CompressionFormat);
                filesToWrite.Add(new PackFileWriteInformation(packFile, file.Key, 0, fileCompressionInfo));
            }

            _logger.Here().Information("Finished building FileTable");

            return filesToWrite;
        }

        static void SerialiseFileTable(List<PackFileWriteInformation> fileMetaData, PackFileContainer container, PackFileVersion version, BinaryWriter writer)
        {
            _logger.Here().Information("Starting SerialiseFileTable");

            // Write file table
            // FileStartPosition
            // TimeStamp
            // Alignment
            // Padding
            // Compression
            // UncompressedSize
            // FileName
            // ZeroTerminator for FileName
            foreach (var file in fileMetaData)
            {
                // File size placeholder (rewritten later)
                var sizePosition = writer.BaseStream.Position;
                writer.Write(0);
                file.SizePosition = sizePosition;   

                // Timestamp
                if (container.Header.HasIndexWithTimeStamp)
                    writer.Write(0);

                // We do not align or pad the file's data
                if (version >= PackFileVersion.PFH7)
                    writer.Write((byte)0);
                if (version >= PackFileVersion.PFH8)
                    writer.Write((ushort)0);

                // Even if we do not compress we always need to write this
                var shouldCompress = file.CompressionInfo.IntendedCompressionFormat != CompressionFormat.None;
                if (version >= PackFileVersion.PFH6)
                    writer.Write(FileCompression.GetCompressionFormatId(file.CompressionInfo.IntendedCompressionFormat));
                else if (version == PackFileVersion.PFH5)
                    writer.Write(shouldCompress);

                // Uncompressed size placeholder (rewritten later)
                if (version >= PackFileVersion.PFH6 && shouldCompress)
                {
                    file.UncompressedSizePosition = writer.BaseStream.Position;
                    writer.Write(0u);
                }

                // Filename
                var fileNameBytes = Encoding.UTF8.GetBytes(file.FullFileName);
                writer.Write(fileNameBytes);
                writer.Write((byte)0); // Zero terminator
            }

            _logger.Here().Information("Finished SerialiseFileTable");
        }

        static List<PackFileSourceUpdate> SerialiseFileBlob(string outputFileName, List<PackFileWriteInformation> fileMetaDataTabel, PackFileVersion version, bool isEncrypted, BinaryWriter writer, Game game)
        {
            _logger.Here().Information("Starting SerialiseFileBlob");

            var sourceUpdates = new List<PackFileSourceUpdate>(fileMetaDataTabel.Count);
            var packedFileSourceParent = new PackedFileSourceParent { FilePath = outputFileName, Game = game };

            var hasUncompressedSizePrefix = version < PackFileVersion.PFH6;

            // Waiting on the compression jobs on the UI thread would let WPF handle window messages meanwhile, so a click or
            // timer could re-enter AE halfway through writing the pack
            using var processingDisabled = Dispatcher.FromThread(Thread.CurrentThread)?.DisableProcessing();

            var pendingFiles = new Queue<PendingFile>();
            long pendingSize = 0;

            foreach (var fileMetaData in fileMetaDataTabel)
            {
                // Write files to the pack in order until there is room in memory for the next one
                var size = GetUncompressedSize(fileMetaData.PackFile.DataSource);
                while (pendingFiles.Count > 0 && (pendingFiles.Count >= Environment.ProcessorCount || pendingSize + size > MaxPendingSize))
                {
                    var nextFile = pendingFiles.Dequeue();
                    sourceUpdates.Add(WriteFile(nextFile, packedFileSourceParent, hasUncompressedSizePrefix, isEncrypted, writer, game));
                    pendingSize -= nextFile.UncompressedSize;
                }

                // Read file data
                var uncompressedData = ReadFile(fileMetaData);

                // Compress if needed
                var data = Task.FromResult(uncompressedData);
                if (fileMetaData.CompressionInfo.IntendedCompressionFormat != CompressionFormat.None)
                    data = Task.Run(() => CompressFile(fileMetaData, uncompressedData, hasUncompressedSizePrefix));

                pendingFiles.Enqueue(new PendingFile(fileMetaData, data, uncompressedData.Length));
                pendingSize += uncompressedData.Length;
            }

            // Write the remaining files
            foreach (var file in pendingFiles)
                sourceUpdates.Add(WriteFile(file, packedFileSourceParent, hasUncompressedSizePrefix, isEncrypted, writer, game));

            _logger.Here().Information("Finished SerialiseFileBlob");
            return sourceUpdates;
        }

        private static PackFileSourceUpdate WriteFile(PendingFile file, PackedFileSourceParent packedFileSourceParent, bool hasUncompressedSizePrefix, bool isEncrypted, BinaryWriter writer, Game game)
        {
            var fileMetaData = file.WriteInformation;
            var data = file.Data.GetAwaiter().GetResult();

            if (isEncrypted)
                data = EncryptFile(fileMetaData, data, game);

            uint uncompressedSize = 0;
            var shouldCompress = fileMetaData.CompressionInfo.IntendedCompressionFormat != CompressionFormat.None;
            if (shouldCompress)
                uncompressedSize = (uint)file.UncompressedSize;

            // Write the data
            var offset = writer.BaseStream.Position;
            writer.Write(data);

            // Patch the size from the position stored earlier
            var currentPosition = writer.BaseStream.Position;
            writer.BaseStream.Position = fileMetaData.SizePosition;
            writer.Write(data.Length);

            if (shouldCompress && !hasUncompressedSizePrefix)
            {
                writer.BaseStream.Position = fileMetaData.UncompressedSizePosition;
                writer.Write(uncompressedSize);
            }

            writer.BaseStream.Position = currentPosition;

            var newSource = new PackedFileSource(
                packedFileSourceParent,
                offset,
                data.Length,
                isEncrypted,
                shouldCompress,
                fileMetaData.CompressionInfo.IntendedCompressionFormat,
                uncompressedSize)
            {
                UncompressedSizePrefix = hasUncompressedSizePrefix
            };

            return new PackFileSourceUpdate(fileMetaData.PackFile, fileMetaData.FullFileName, newSource, SHA256.HashData(data));
        }

        private static byte[] ReadFile(PackFileWriteInformation fileMetaData)
        {
            var dataSource = fileMetaData.PackFile.DataSource;
            var shouldCompress = fileMetaData.CompressionInfo.IntendedCompressionFormat != CompressionFormat.None;

            // Compressing needs the uncompressed data
            if (shouldCompress)
                return dataSource.ReadData();

            if (fileMetaData.CompressionInfo.DecompressBeforeSaving == false && dataSource is PackedFileSource packedFileSource)
                return packedFileSource.ReadDataWithoutDecompressing();

            return dataSource.ReadData();
        }

        private static byte[] EncryptFile(PackFileWriteInformation fileMetaData, byte[] data, Game game)
        {
            var encryptedData = FileEncryption.Encrypt(data, game);

            // Sanity check
            if (!FileEncryption.Decrypt(encryptedData, game).AsSpan().SequenceEqual(data))
                throw new InvalidDataException($"'{fileMetaData.FullFileName}' does not decrypt to the same content, so the pack was not saved.");

            return encryptedData;
        }

        private static byte[] CompressFile(PackFileWriteInformation fileMetaData, byte[] uncompressedData, bool hasUncompressedSizePrefix)
        {
            var compressionFormat = fileMetaData.CompressionInfo.IntendedCompressionFormat;
            var compressedData = FileCompression.Compress(uncompressedData, compressionFormat, hasUncompressedSizePrefix);

            // Sanity check
            var decompressedData = FileCompression.Decompress(compressedData, uncompressedData.Length, compressionFormat, hasUncompressedSizePrefix);
            if (decompressedData.Length != uncompressedData.Length)
                throw new InvalidDataException($"Decompressed bytes {decompressedData.Length:N0} does not match the expected uncompressed bytes {uncompressedData.Length:N0}.");
            if (!decompressedData.AsSpan().SequenceEqual(uncompressedData))
                throw new InvalidDataException($"'{fileMetaData.FullFileName}' does not decompress to the same content, so the pack was not saved.");

            return compressedData;
        }

        internal static long GetUncompressedSize(IDataSource dataSource)
        {
            if (dataSource is PackedFileSource packedFileSource && packedFileSource.IsCompressed)
                return packedFileSource.UncompressedSize;

            return dataSource.Size;
        }
    }
}
