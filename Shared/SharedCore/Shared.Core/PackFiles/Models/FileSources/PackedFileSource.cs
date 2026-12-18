using Shared.ByteParsing;
using Shared.Core.Games;
using Shared.Core.PackFiles.ErrorHandling;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.PackFiles.Models.FileSources
{
    public class PackedFileSourceParent
    {
        public required string FilePath { get; set; }
        public required Game Game { get; set; }

        // The pack as AE last loaded or saved it. Null for packs that are never checked (CA packs).
        public PackFileStamp? ExpectedStamp { get; set; }

        public bool HasChangedOnDisk => ExpectedStamp != null && ExpectedStamp != PackFileStamp.Read(FilePath);

        public void EnsureGame(Game game)
        {
            var selectedGame = GameInformationDatabase.GetGameById(game);
            var sourceGame = GameInformationDatabase.GetGameById(Game);
            if (Game != game)
                throw new InvalidOperationException($"The source uses {sourceGame.DisplayName}, but the selected game is {selectedGame.DisplayName}.");
        }

        public void EnsureUnchanged()
        {
            if (HasChangedOnDisk)
                throw new PackFileChangedOnDiskException(FilePath);
        }
    }

    public record PackFileStamp(long Length, DateTime LastWriteTimeUtc)
    {
        public static PackFileStamp? Read(string path)
        {
            var info = new FileInfo(path);
            return info.Exists ? new PackFileStamp(info.Length, info.LastWriteTimeUtc) : null;
        }
    }

    public record PackedFileSource : IDataSource
    {
        public long Offset { get; private set; }
        public long Size { get; private set; }
        public bool IsEncrypted { get; private set; }
        public bool IsCompressed { get; set; }
        public CompressionFormat CompressionFormat { get; set; }
        public uint UncompressedSize { get; set; }
        public PackedFileSourceParent Parent { get; set; }

        // In PFH5 files (and Troy PFH6 entries which for some reason are in the PFH5 format), compressed data
        // starts with its 4 byte uncompressed size. In PFH6, 7, and 8 files the uncompressed size is in the
        // pack's index instead, so the compressed data starts straight away.
        // Reading and writing a pack set this from the pack's own entries, so a pack of another version than the
        // game's reads right. A source made without it, as from the CA pack cache, goes by the game's pack version:
        // CA packs are always in their game's version, which is PFH5 for Troy.
        public bool? UncompressedSizePrefix { get; init; }

        private bool HasUncompressedSizePrefix => UncompressedSizePrefix ?? GameInformationDatabase.GetGameById(Parent.Game).PackFileVersion < PackFileVersion.PFH6;

        public PackedFileSource(
            PackedFileSourceParent parent,
            long offset,
            long length,
            bool isEncrypted,
            bool isCompressed,
            CompressionFormat compressionFormat,
            uint uncompressedSize)
        {
            Offset = offset;
            Parent = parent;
            Size = length;
            IsEncrypted = isEncrypted;
            IsCompressed = isCompressed;
            CompressionFormat = compressionFormat;
            UncompressedSize = uncompressedSize;
        }

        public byte[] ReadData()
        {
            GameInformationDatabase.GetGameById(Parent.Game);
            Parent.EnsureUnchanged();
            using var stream = File.Open(Parent.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return ReadData(stream);
        }

        public byte[] ReadData(Stream knownStream)
        {
            GameInformationDatabase.GetGameById(Parent.Game);
            var data = new byte[Size];
            knownStream.Seek(Offset, SeekOrigin.Begin);
            knownStream.ReadExactly(data, 0, (int)Size);

            if (IsEncrypted)
                data = FileEncryption.Decrypt(data, Parent.Game);

            if (IsCompressed)
            {
                data = FileCompression.Decompress(data, (int)UncompressedSize, CompressionFormat, HasUncompressedSizePrefix);
                if (data.Length != UncompressedSize)
                    throw new InvalidDataException($"Decompressed bytes {data.Length:N0} does not match the expected uncompressed bytes {UncompressedSize:N0}.");
            }

            return data;
        }

        public byte[] PeekData(int size)
        {
            byte[] data;

            GameInformationDatabase.GetGameById(Parent.Game);
            Parent.EnsureUnchanged();
            using (var stream = File.Open(Parent.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                stream.Seek(Offset, SeekOrigin.Begin);

                if (!IsEncrypted && !IsCompressed)
                {
                    data = new byte[Math.Min(size, Size)];
                    stream.ReadExactly(data);
                }
                else
                {
                    data = new byte[Size];
                    stream.ReadExactly(data);

                    if (IsEncrypted)
                        data = FileEncryption.Decrypt(data, Parent.Game);

                    if (IsCompressed)
                    {
                        data = FileCompression.Decompress(data, size, CompressionFormat, HasUncompressedSizePrefix);
                        if (data.Length != size)
                            throw new InvalidDataException($"Decompressed bytes {data.Length:N0} does not match the expected uncompressed bytes {size:N0}.");
                    }
                }
            }           

            return data;
        }

        public byte[] ReadDataWithoutDecompressing()
        {
            GameInformationDatabase.GetGameById(Parent.Game);
            var data = new byte[Size];

            Parent.EnsureUnchanged();
            using (var stream = File.Open(Parent.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                stream.Seek(Offset, SeekOrigin.Begin);
                stream.ReadExactly(data);
            }

            if (IsEncrypted)
                data = FileEncryption.Decrypt(data, Parent.Game);

            return data;
        }

        public ByteChunk ReadDataAsChunk() => new ByteChunk(ReadData());
    }
}
