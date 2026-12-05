using Shared.ByteParsing;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.PackFiles.Models.FileSources
{
    public class MemorySource : IDataSource
    {
        public long Size { get; private set; }

        private readonly byte[] _data;

        public MemorySource(byte[] data)
        {
            Size = data.Length;
            _data = data;
        }

        public byte[] ReadData()
        {
            return _data;
        }

        /// <summary>The first <paramref name="size"/> bytes, or the whole file if it is shorter.</summary>
        public byte[] PeekData(int size) => _data[..Math.Min(size, _data.Length)];

        public ByteChunk ReadDataAsChunk() => new ByteChunk(ReadData());

        public CompressionFormat CompressionFormat { get => CompressionFormat.None; }

        public static MemorySource FromFile(string path) => new MemorySource(File.ReadAllBytes(path));
    }
}
