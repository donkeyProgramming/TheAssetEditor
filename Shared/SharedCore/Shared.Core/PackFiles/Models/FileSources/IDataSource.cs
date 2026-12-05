using Shared.ByteParsing;
using Shared.Core.PackFiles.Utility;

namespace Shared.Core.PackFiles.Models.FileSources
{
    public interface IDataSource
    {
        long Size { get; }
        byte[] ReadData();
        /// <summary>The first <paramref name="size"/> bytes, or the whole file if it is shorter.</summary>
        byte[] PeekData(int size);
        ByteChunk ReadDataAsChunk();

        CompressionFormat CompressionFormat { get; }
    }
}
