using Shared.ByteParsing;
using Shared.Core.Games;
using Shared.Core.PackFiles.ErrorHandling;

namespace Shared.Core.PackFiles.Models.FileSources
{
    public class FileSystemSource : IDataSource
    {
        // ReadData returns the whole file as one array, so this is as large as a file can be (just under 2 GB)
        public static long MaxFileSize => Array.MaxLength;

        public long Size { get; private set; } = 0;

        protected string _filepath;

        // When the file was last written as this source saw it. Together with Size this tells a write by another
        // program from the watcher's late report of a write AE made itself.
        public DateTime LastWriteTimeUtc { get; private set; }

        public FileSystemSource(string filepath)
            : base()
        {
            var info = new FileInfo(filepath);
            var size = info.Length;
            if (size > MaxFileSize)
                throw new FileTooLargeException(filepath, size, MaxFileSize);

            Size = size;
            LastWriteTimeUtc = info.LastWriteTimeUtc;
            _filepath = filepath;
        }

        // False once something has written the file since this source was made
        public bool MatchesFileOnDisk(string filepath)
        {
            if (!string.Equals(Path.GetFullPath(filepath), Path.GetFullPath(_filepath), StringComparison.OrdinalIgnoreCase))
                return false;

            var info = new FileInfo(_filepath);
            return info.Exists && info.Length == Size && info.LastWriteTimeUtc == LastWriteTimeUtc;
        }

        public bool IsSameVersionAs(FileSystemSource other) => Size == other.Size && LastWriteTimeUtc == other.LastWriteTimeUtc;

        public byte[] ReadData() => File.ReadAllBytes(_filepath);

        public byte[] PeekData(int size)
        {
            using var reader = new BinaryReader(new FileStream(_filepath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            return reader.ReadBytes(size);
        }

        public ByteChunk ReadDataAsChunk() => new ByteChunk(ReadData());

        public CompressionFormat CompressionFormat { get => CompressionFormat.None; }
    }
}
